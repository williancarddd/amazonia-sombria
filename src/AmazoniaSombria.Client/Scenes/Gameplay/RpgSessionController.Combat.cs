using System.Globalization;
using System.Text.Json;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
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

public sealed partial class RpgSessionController
{
    // Targeting and launch geometry (technical, not balance): cursor pick radii, lock-on search slack and the
    // muzzle offset/height of basic-attack projectiles.
    private const float HoverPickRadiusMeters = 1.35f;
    private const float ClickPickRadiusMeters = 0.15f;
    private const float MarkSearchSlackMeters = 2.5f;
    private const float MinMarkSearchRadiusMeters = 11f;
    private const float MarkKeepSlackMeters = 4.5f;
    private const float MinMarkKeepDistanceMeters = 14f;
    private const float MuzzleOffsetMeters = 0.78f;
    private const float MuzzleHeightMeters = 1.05f;
    private const float ProjectileHoverHeightMeters = 1.02f;

    /// <summary>
    /// The enemy ability pack (V51), built once in the constructor from every enemy's <c>behavior_json.abilities</c>
    /// (strict in DEBUG, so a bad entry fails when the session starts; lenient in Release, where it is logged and
    /// disabled; a content test parses the seed strictly).
    /// </summary>
    private readonly NpcAbilityDirector _npcAbilities;

    private NpcAbilityDirector NpcAbilities => _npcAbilities;

    /// <summary>
    /// One fixed step of <paramref name="unit"/>'s abilities, which only run while it is alive; each reads what the
    /// enemy knows: a boss's knockback-immunity window runs while it is engaged (V51), the Eco-Faminto's voice lure while
    /// it is unaware in the Breu (V70). A sprung lure makes the enemy notice the player at once, as a hit would.
    /// </summary>
    private void TickNpcAbilities(EnemyUnit unit, float dt, bool isBreu, Actor? prey)
    {
        var situation = new NpcAbilitySituation(unit.Brain.CurrentStateId, unit.Brain.Context.TargetKnown, isBreu, prey);
        var signals = NpcAbilities.Tick(unit.Actor, unit.Definition, in situation, dt);
        if ((signals & NpcAbilitySignals.RevealsPrey) != 0)
        {
            unit.Awareness.Alarm();
            unit.Brain.Provoke(PlayerActor.Position, _enemyProvokedMemorySeconds);
        }
    }

    /// <summary>The player as the enemy abilities may perceive them this step: alive, not dying, not invisible.</summary>
    private Actor? PerceivablePrey() =>
        PlayerActor.Health is { IsAlive: true } && !IsPlayerDying && !PlayerIsInvisible ? PlayerActor : null;

    /// <summary>
    /// The ground questions of the NPC abilities (V70), answered from the common enemy's navigation grid: the voice of a
    /// lure is kept on cells an enemy could walk to in a straight line (supercover line of sight, so a thin diagonal wall
    /// is not skipped), at the terrain height there; it springs only for a player with a clear walkable line to it and
    /// within the enemy melee height reach of the ground under it (<c>enemy_melee_height_tolerance_m</c>).
    /// </summary>
    private sealed class NpcAbilityGround(RpgSessionController session) : INpcAbilityWorld
    {
        /// <summary>How far an end of a reach line may be snapped to a walkable cell (a player brushing a trunk).</summary>
        private const int SnapRadiusCells = 2;

        public Vector3 FurthestWalkablePoint(Vector3 from, Vector3 to)
        {
            var grid = session.Navigation.Grid;
            var start = grid.WorldToCell(from);
            var delta = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
            float length = delta.Length();
            Vector3 best = from;
            if (length > 1e-4f && grid.IsWalkable(start))
            {
                var direction = delta / length;
                float step = grid.CellSizeMeters;
                for (float d = step; d < length + step; d += step)
                {
                    var probe = from + direction * MathF.Min(d, length);
                    if (!grid.HasLineOfSight(start, grid.WorldToCell(probe)))
                        break;
                    best = probe;
                }
            }
            return session.PlaceOnGround(best.X, best.Z);
        }

        public bool IsWithinReach(Vector3 point, Vector3 targetFeet)
        {
            float ground = session._terrain.GetHeight(point.X, point.Z);
            if (MathF.Abs(targetFeet.Y - ground) > session._aiTuning.MeleeHeightToleranceMeters)
                return false;
            var grid = session.Navigation.Grid;
            return grid.TryFindNearestWalkable(grid.WorldToCell(point), SnapRadiusCells, out var a) &&
                   grid.TryFindNearestWalkable(grid.WorldToCell(targetFeet), SnapRadiusCells, out var b) &&
                   grid.HasLineOfSight(a, b);
        }
    }

    /// <summary>
    /// Returns the hit-stop duration multiplier for the currently equipped weapon (light / medium / heavy),
    /// or the reduced <c>hit_stop_ranged_basic_mult</c> for ranged basic-attack hits so ranged players do not stall
    /// while kiting (<see cref="Presentation.Feedback.HitStopTuning.WeaponMultiplier"/>).
    /// </summary>
    public float GetCurrentWeaponHitStopMultiplier(bool isBasicAttack)
    {
        var profile = ResolveEquippedWeaponProfile(out _);
        return _hitStop.WeaponMultiplier(profile.HitWeight, isBasicAttack && profile.CombatRange == WeaponCombatRange.Ranged);
    }

    /// <summary>Returns the equipped ranged weapon's maximum basic-attack reach, or zero for melee.</summary>
    public float GetRangedBasicAttackRangeMeters()
    {
        var profile = ResolveEquippedWeaponProfile(out _);
        return profile.CombatRange == WeaponCombatRange.Ranged ? profile.ProjectileRangeMeters : 0f;
    }

    private WeaponCombatProfile ResolveEquippedWeaponProfile(out ItemDefinition? weaponDef)
    {
        weaponDef = Equipment.Get(EquipmentSlot.Weapon) is { } stack &&
                    _data.Items.TryGetValue(stack.ItemId, out var def)
            ? def
            : null;
        return weaponDef is not null && _weaponProfiles.TryGetValue(weaponDef.Id, out var profile)
            ? profile
            : _unarmedProfile;
    }

    /// <summary>Returns the currently marked live enemy or destructible prop, clearing the mark if dead/missing.</summary>
    public Actor? GetMarkedTarget()
    {
        if (MarkedTargetId is not { } id)
            return null;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var actor = Enemies[i].Actor;
            if (actor.Id == id)
            {
                if (actor.Health is { IsAlive: true })
                    return actor;
                MarkedTargetId = null;
                return null;
            }
        }

        for (int i = 0; i < DestructibleProps.Count; i++)
        {
            var actor = DestructibleProps[i].Actor;
            if (actor.Id == id)
            {
                if (actor.Health is { IsAlive: true })
                    return actor;
                MarkedTargetId = null;
                return null;
            }
        }

        MarkedTargetId = null;
        return null;
    }

    /// <summary>Returns the currently marked live <see cref="EnemyUnit"/>, or null if none or not an enemy.</summary>
    public EnemyUnit? GetMarkedEnemyUnit()
    {
        if (MarkedTargetId is not { } id)
            return null;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            if (unit.Actor.Id == id && unit.Actor.Health is { IsAlive: true })
                return unit;
        }
        return null;
    }

    /// <summary>Finds the closest live <see cref="EnemyUnit"/> near <paramref name="worldPoint"/>.</summary>
    public EnemyUnit? FindEnemyNear(Vector3 worldPoint, float maxRadiusMeters = HoverPickRadiusMeters)
    {
        EnemyUnit? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            var actor = unit.Actor;
            if (actor.Health is not { IsAlive: true })
                continue;
            float dx = actor.Position.X - worldPoint.X;
            float dz = actor.Position.Z - worldPoint.Z;
            float distSq = dx * dx + dz * dz;
            float limit = maxRadiusMeters + actor.RadiusMeters;
            if (distSq <= limit * limit && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = unit;
            }
        }

        return best;
    }

    /// <summary>Returns the closest live engaged boss within <paramref name="maxDistanceMeters"/> of the player.</summary>
    public EnemyUnit? FindEngagedBoss(float maxDistanceMeters = 36f)
    {
        EnemyUnit? best = null;
        float bestDistSq = maxDistanceMeters * maxDistanceMeters;
        Vector3 playerPos = PlayerActor.Position;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            if (!unit.Definition.IsBoss || unit.Actor.Health is not { IsAlive: true })
                continue;
            if (unit.Brain.CurrentStateId is not (EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover))
                continue;

            float dx = unit.Actor.Position.X - playerPos.X;
            float dz = unit.Actor.Position.Z - playerPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                best = unit;
            }
        }

        return best;
    }

    public BossEncounterProfile? GetBossEncounter(string enemyId) =>
        _bossEncounters.TryGetValue(enemyId, out var profile) ? profile : null;

    public bool HasNpcAbility(string enemyId, string abilityId) =>
        _npcAbilities.HasAbility(enemyId, abilityId);

    /// <summary>Finds the closest named NPC interactable near <paramref name="worldPoint"/>.</summary>
    public (WorldInteractable Item, NpcDefinition Npc)? FindNpcNear(Vector3 worldPoint, float maxRadiusMeters = 1.5f)
    {
        (WorldInteractable, NpcDefinition)? best = null;
        float bestDistSq = maxRadiusMeters * maxRadiusMeters;

        for (int i = 0; i < Interactables.Count; i++)
        {
            var item = Interactables[i];
            if (ResolveNpcForInteractable(item) is not { } npc)
                continue;

            float dx = item.Position.X - worldPoint.X;
            float dz = item.Position.Z - worldPoint.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                best = (item, npc);
            }
        }

        return best;
    }

    /// <summary>Returns the NPC currently in an active Dialogue or Shop interaction, with its portrait mood if any.</summary>
    public (NpcDefinition Npc, string? PortraitMood)? GetActiveInteractingNpc()
    {
        if (ActiveModal == RpgModalKind.Dialogue &&
            Dialogue.CurrentLine?.SpeakerNpcId is { } speakerId &&
            Data.Npcs.TryGetValue(speakerId, out var speaker))
        {
            return (speaker, Dialogue.CurrentLine.PortraitMood);
        }

        if (ActiveModal == RpgModalKind.Shop &&
            !string.IsNullOrEmpty(ActiveShopId) &&
            Data.Shops.TryGetValue(ActiveShopId, out var shop) &&
            Data.Npcs.TryGetValue(shop.NpcId, out var merchant))
        {
            return (merchant, null);
        }

        return null;
    }

    /// <summary>Returns the named NPC for the nearest interactable in interaction range, or null.</summary>
    public NpcDefinition? GetNearbyInteractableNpc() =>
        FindNearestInteractable() is { } nearest ? ResolveNpcForInteractable(nearest) : null;

    private NpcDefinition? ResolveNpcForInteractable(WorldInteractable item)
    {
        string? npcId = item.Kind switch
        {
            "npc" => item.Id,
            "shop" => Data.Shops.TryGetValue(item.Id, out var shop) ? shop.NpcId : null,
            "marker_dialogue" => ResolveMarkerDialogueNpcId(item.Id),
            _ => null,
        };
        return npcId is not null && Data.Npcs.TryGetValue(npcId, out var npc) ? npc : null;
    }

    /// <summary>Finds the closest live enemy or destructible prop near a world point.</summary>
    public Actor? FindTargetNear(Vector3 worldPoint, float maxRadiusMeters = HoverPickRadiusMeters)
    {
        Actor? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var actor = Enemies[i].Actor;
            if (actor.Health is not { IsAlive: true })
                continue;
            float dx = actor.Position.X - worldPoint.X;
            float dz = actor.Position.Z - worldPoint.Z;
            float distSq = dx * dx + dz * dz;
            float limit = maxRadiusMeters + actor.RadiusMeters;
            if (distSq <= limit * limit && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = actor;
            }
        }

        for (int i = 0; i < DestructibleProps.Count; i++)
        {
            var actor = DestructibleProps[i].Actor;
            if (actor.Health is not { IsAlive: true })
                continue;
            float dx = actor.Position.X - worldPoint.X;
            float dz = actor.Position.Z - worldPoint.Z;
            float distSq = dx * dx + dz * dz;
            float limit = maxRadiusMeters + actor.RadiusMeters;
            if (distSq <= limit * limit && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = actor;
            }
        }

        return best;
    }

    /// <summary>
    /// Marks the target under the cursor, toggles off if already marked, or marks the nearest threat in range.
    /// A marked target lets ranged weapons attack while walking.
    /// </summary>
    public bool ToggleMarkTarget(Vector3 aimWorldPoint)
    {
        if (PlayerActor.Health is not { IsAlive: true })
            return false;

        if (FindTargetNear(aimWorldPoint, HoverPickRadiusMeters) is { } hovered)
        {
            if (MarkedTargetId == hovered.Id)
            {
                MarkedTargetId = null;
                _autoAttackEngaged = false;
                _events.Publish(new UiFeedback(UiSound.Back));
            }
            else
            {
                MarkedTargetId = hovered.Id;
                _autoAttackEngaged = false;
                _events.Publish(new UiFeedback(UiSound.Select));
            }
            return true;
        }

        if (MarkedTargetId.HasValue)
        {
            MarkedTargetId = null;
            _autoAttackEngaged = false;
            _events.Publish(new UiFeedback(UiSound.Back));
            return true;
        }

        var profile = ResolveEquippedWeaponProfile(out _);
        float searchRange = MathF.Max(profile.ProjectileRangeMeters + MarkSearchSlackMeters, MinMarkSearchRadiusMeters);
        Actor? nearest = FindTargetNear(PlayerActor.Position, searchRange);
        if (nearest is null)
            return false;

        MarkedTargetId = nearest.Id;
        _events.Publish(new UiFeedback(UiSound.Select));
        return true;
    }

    private void ValidateMarkedTarget()
    {
        if (GetMarkedTarget() is not { } target)
        {
            _autoAttackEngaged = false;
            return;
        }

        var profile = ResolveEquippedWeaponProfile(out _);
        float maxMarkDistance = MathF.Max(profile.ProjectileRangeMeters + MarkKeepSlackMeters, MinMarkKeepDistanceMeters);
        float dx = target.Position.X - PlayerActor.Position.X;
        float dz = target.Position.Z - PlayerActor.Position.Z;
        if (dx * dx + dz * dz > maxMarkDistance * maxMarkDistance)
        {
            MarkedTargetId = null;
            _autoAttackEngaged = false;
        }
    }

    /// <summary>
    /// Fires a basic attack automatically against the marked target when auto-attack is engaged and the target
    /// is within the equipped weapon's effective range.
    /// </summary>
    public bool TryAutoAttackMarkedTarget()
    {
        if (!_autoAttackEngaged || _basicAttackCooldown > 0f || _pendingAttackRemaining >= 0f || PlayerActor.Health is not { IsAlive: true })
            return false;

        if (GetMarkedTarget() is not { } target)
        {
            _autoAttackEngaged = false;
            return false;
        }

        var profile = ResolveEquippedWeaponProfile(out _);
        float maxReach = profile.CombatRange == WeaponCombatRange.Ranged
            ? profile.ProjectileRangeMeters + target.RadiusMeters
            : profile.EffectiveMeleeReachMeters + target.RadiusMeters;

        if (HorizontalDistance(PlayerActor.Position, target.Position) > maxReach)
            return false;

        return TryBasicAttack(target.Position, fromAutoAttack: true);
    }

    /// <summary>
    /// Starts a basic attack (melee swing or ranged launch) toward <paramref name="aimWorldPoint"/>.
    /// Clicking Attack on an enemy marks it and engages continuous auto-attack on that target.
    /// Attack cooldown and windup scale with the player's current attack speed multiplier.
    /// </summary>
    public bool TryBasicAttack(Vector3 aimWorldPoint, bool fromAutoAttack = false)
    {
        if (_basicAttackCooldown > 0f || _pendingAttackRemaining >= 0f || PlayerActor.Health is not { IsAlive: true })
            return false;

        CancelPickupChannel();

        var profile = ResolveEquippedWeaponProfile(out var weaponDef);
        bool isRanged = profile.CombatRange == WeaponCombatRange.Ranged;

        if (!fromAutoAttack)
        {
            // Clicking directly on an enemy/destructible prop marks it and engages continuous auto-attack.
            if (FindTargetNear(aimWorldPoint, ClickPickRadiusMeters) is { } clickedTarget)
            {
                MarkedTargetId = clickedTarget.Id;
                _autoAttackEngaged = true;
            }
            else if (MarkedTargetId.HasValue)
            {
                // Clicking Attack while a target is already marked also engages auto-attack on it.
                _autoAttackEngaged = true;
            }
            else
            {
                _autoAttackEngaged = false;
            }
        }

        Actor? markedTarget = GetMarkedTarget();
        bool canMoveWhileAttacking = isRanged && markedTarget is not null;

        Vector3 projectileAimPoint = canMoveWhileAttacking ? markedTarget!.Position : aimWorldPoint;
        _pendingAttackTargetRangeMeters = MathF.Max(
            0.1f,
            HorizontalDistance(PlayerActor.Position, projectileAimPoint) - MuzzleOffsetMeters);
        _pendingAttackTarget = isRanged ? markedTarget : null;

        Vector3 effectiveAim = canMoveWhileAttacking ? markedTarget!.Position : aimWorldPoint;
        float speedMult = CurrentAttackSpeedMultiplier;
        float effectiveCooldown = DerivedStats.ScaledAttackDuration(_basicAttackCooldownSeconds, speedMult);
        float effectiveWindup = DerivedStats.ScaledAttackDuration(_basicAttackWindupSeconds, speedMult);

        _basicAttackCooldown = effectiveCooldown;
        if (!canMoveWhileAttacking)
            _movementLockRemaining = MathF.Max(_movementLockRemaining, effectiveCooldown);

        Vector3 dir = effectiveAim - PlayerActor.Position;
        dir.Y = 0f;
        if (dir.LengthSquared() > 1e-4f)
            dir.Normalize();
        else
            dir = PlayerActor.Forward;

        LastBasicAttackDirection = dir;
        string? weaponId = weaponDef?.Id;
        string combatRangeStr = isRanged ? "ranged" : "melee";

        // Pick a non-repeating variation seed [0..3] so consecutive claw/blade swings visually vary.
        int variation = _rng.Next(4);
        if (variation == _lastAttackVariation)
            variation = (variation + 1 + _rng.Next(3)) % 4;
        _lastAttackVariation = variation;

        _pendingAttackWeaponId = weaponId;
        _pendingAttackProfile = profile;
        _pendingAttackVariation = variation;

        _events.Publish(new BasicAttackStarted(
            PlayerActor.Id,
            PlayerActor.Position,
            dir,
            effectiveWindup,
            weaponId,
            combatRangeStr,
            profile.VfxProfile,
            variation));

        if (effectiveWindup <= 0f)
        {
            ResolveBasicAttackHit(dir);
        }
        else
        {
            _pendingAttackDirection = dir;
            _pendingAttackRemaining = effectiveWindup;
        }
        return true;
    }

    private void ResolveBasicAttackHit(Vector3 dir)
    {
        if (PlayerActor.Health is not { IsAlive: true })
            return;

        var profile = _pendingAttackProfile;
        string? weaponId = _pendingAttackWeaponId;
        string combatRangeStr = profile.CombatRange == WeaponCombatRange.Ranged ? "ranged" : "melee";

        if (profile.CombatRange == WeaponCombatRange.Ranged)
        {
            if (_pendingAttackTarget?.Health is { IsAlive: true })
            {
                dir = _pendingAttackTarget.Position - PlayerActor.Position;
                dir.Y = 0f;
                if (dir.LengthSquared() > 1e-4f)
                    dir.Normalize();
                else
                    dir = PlayerActor.Forward;
                LastBasicAttackDirection = dir;
                _pendingAttackTargetRangeMeters = MathF.Max(
                    0.1f,
                    HorizontalDistance(PlayerActor.Position, _pendingAttackTarget.Position) - MuzzleOffsetMeters);
                _events.Publish(new BasicAttackAimChanged(PlayerActor.Id, dir));
            }
            LaunchPlayerProjectile(dir, weaponId, profile, _pendingAttackTargetRangeMeters);
            return;
        }

        float meleeRange = profile.EffectiveMeleeReachMeters;
        var bonuses = Equipment.ComputeActiveBonuses(_data);
        bool hitAny = false;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var enemy = Enemies[i].Actor;
            if (enemy.Health is not { IsAlive: true })
                continue;

            Vector3 toEnemy = enemy.Position - PlayerActor.Position;
            toEnemy.Y = 0f;
            float dist = toEnemy.Length();
            if (dist > meleeRange + enemy.RadiusMeters)
                continue;

            if (dist > 0.01f && Vector3.Dot(toEnemy / dist, dir) < _basicAttackArcCos)
                continue;

            // Same rule as enemy swings and ability shapes: no hit through a trunk or rock.
            if (StrikeRaycast(PlayerActor.Position, enemy.Position, out _))
                continue;

            var req = new DamageRequest(PlayerActor.Id, enemy.Id, null, _basicAttackDamage, enemy.Position, dir * _basicAttackKnockbackMeters);
            var res = Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, bonuses.AttackPower, 0f);
            if (res.Applied)
                hitAny = true;
        }

        // Destructible props (e.g. M1 training posts, D14) respond to basic attacks just like enemies.
        for (int i = 0; i < DestructibleProps.Count; i++)
        {
            var propActor = DestructibleProps[i].Actor;
            if (propActor.Health is not { IsAlive: true })
                continue;

            Vector3 toProp = propActor.Position - PlayerActor.Position;
            toProp.Y = 0f;
            float dist = toProp.Length();
            if (dist > meleeRange + propActor.RadiusMeters)
                continue;

            if (dist > 0.01f && Vector3.Dot(toProp / dist, dir) < _basicAttackArcCos)
                continue;

            var req = new DamageRequest(PlayerActor.Id, propActor.Id, null, _basicAttackDamage, propActor.Position, Vector3.Zero);
            var res = Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, bonuses.AttackPower, 0f);
            if (res.Applied)
                hitAny = true;
        }

        _events.Publish(new BasicAttackResolved(
            PlayerActor.Id,
            PlayerActor.Position,
            dir,
            weaponId,
            combatRangeStr,
            profile.VfxProfile,
            profile.HitWeight,
            hitAny,
            _pendingAttackVariation));
    }

    private void LaunchPlayerProjectile(Vector3 dir, string? weaponId, in WeaponCombatProfile profile, float requestedRangeMeters)
    {
        Vector3 launchOrigin = PlayerActor.Position + dir * MuzzleOffsetMeters;
        launchOrigin.Y = _terrain.GetHeight(launchOrigin.X, launchOrigin.Z) + MuzzleHeightMeters;

        int id = _nextPlayerProjectileId++;
        float travelRange = MathF.Min(profile.ProjectileRangeMeters, MathF.Max(0.1f, requestedRangeMeters));
        var projectile = new PlayerProjectile(
            id,
            PlayerActor.Id,
            weaponId,
            profile.VfxProfile,
            launchOrigin,
            dir,
            profile.ProjectileSpeedMps,
            _basicAttackDamage,
            _basicAttackKnockbackMeters * _rangedBasicKnockbackMult,
            _playerProjectileHitRadiusMeters,
            travelRange);

        PlayerProjectiles.Add(projectile);
        _events.Publish(new PlayerProjectileLaunched(
            PlayerActor.Id,
            id,
            weaponId,
            profile.VfxProfile,
            launchOrigin,
            dir,
            profile.ProjectileSpeedMps,
            travelRange));
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = b.X - a.X;
        float dz = b.Z - a.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private void UpdatePlayerProjectiles(float dt, float playerAttackPower)
    {
        for (int i = PlayerProjectiles.Count - 1; i >= 0; i--)
        {
            var proj = PlayerProjectiles[i];
            bool expired = proj.Advance(dt, hoverHeightMeters: ProjectileHoverHeightMeters, _terrain.GetHeight);

            bool hitBlocker = GridRaycaster.TryGetFirstHit(_spatial, proj.PreviousPosition, proj.Position, out float blockerT);
            float obstacleT = hitBlocker ? blockerT : proj.HitTerrain ? 1f : float.PositiveInfinity;

            // Compare contact times along the same segment. Solid geometry wins a tie.
            Actor? bestTarget = null;
            bool bestIsProp = false;
            float bestT = obstacleT;

            for (int e = 0; e < Enemies.Count; e++)
            {
                var enemy = Enemies[e].Actor;
                if (enemy.Health is not { IsAlive: true })
                    continue;

                float combinedRadius = proj.HitRadiusMeters + enemy.RadiusMeters;
                if (PlayerProjectileMath.SegmentIntersectsCircleXZ(
                        proj.PreviousPosition, proj.Position, enemy.Position, combinedRadius, out float t) &&
                    t < bestT)
                {
                    bestT = t;
                    bestTarget = enemy;
                    bestIsProp = false;
                }
            }

            for (int p = 0; p < DestructibleProps.Count; p++)
            {
                var prop = DestructibleProps[p].Actor;
                if (prop.Health is not { IsAlive: true })
                    continue;

                float combinedRadius = proj.HitRadiusMeters + prop.RadiusMeters;
                if (PlayerProjectileMath.SegmentIntersectsCircleXZ(
                        proj.PreviousPosition, proj.Position, prop.Position, combinedRadius, out float t) &&
                    t < bestT)
                {
                    bestT = t;
                    bestTarget = prop;
                    bestIsProp = true;
                }
            }

            if (bestTarget is not null)
            {
                Vector3 hitPos = Vector3.Lerp(proj.PreviousPosition, proj.Position, bestT);
                Vector3 knockback = bestIsProp ? Vector3.Zero : proj.Direction * proj.KnockbackMeters;
                var req = new DamageRequest(proj.SourceId, bestTarget.Id, null, proj.BaseDamage, hitPos, knockback);
                Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, playerAttackPower, 0f);

                _events.Publish(new PlayerProjectileImpacted(
                    proj.SourceId,
                    proj.Id,
                    proj.WeaponItemId,
                    proj.VfxProfile,
                    hitPos,
                    proj.Direction,
                    HitTarget: true,
                    HitObstacle: false));
                PlayerProjectiles.RemoveAt(i);
                continue;
            }

            if (expired || hitBlocker || proj.HitTerrain)
            {
                _events.Publish(new PlayerProjectileImpacted(
                    proj.SourceId,
                    proj.Id,
                    proj.WeaponItemId,
                    proj.VfxProfile,
                    hitBlocker ? Vector3.Lerp(proj.PreviousPosition, proj.Position, blockerT) : proj.Position,
                    proj.Direction,
                    HitTarget: false,
                    HitObstacle: hitBlocker || proj.HitTerrain));
                PlayerProjectiles.RemoveAt(i);
            }
        }
    }
}
