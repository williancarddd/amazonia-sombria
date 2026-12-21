using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Combat;

/// <param name="AlreadyFinal">
/// <see cref="BaseDamage"/> is already a final amount (V66: the storm conduction's share of the damage its lane dealt):
/// offense, Weakened, crit, Marked, frontal armor and defense are skipped; the target's shields and health gate still apply.
/// </param>
public readonly record struct DamageRequest(
    ActorId Source,
    ActorId Target,
    string? SkillId,
    float BaseDamage,
    Vector3 HitPoint,
    Vector3 Knockback,
    bool GuaranteedCritWhenUndetected = false,
    float? CritMultiplierOverride = null,
    bool IgnoreFrontalArmor = false,
    bool AlreadyFinal = false,
    float SkillDamageMultiplier = 1f);

/// <param name="FinalDamage">
/// Damage the hit dealt after every step, shields and the target's health gate included (V62: the overflow a boss's
/// gate keeps out is not counted; a killing blow keeps its full amount); the same amount <see cref="DamageApplied"/> reports.
/// </param>
/// <param name="DamageBeforeGate">The same hit before the health gate (after shields): what the strike was worth, used by
/// conduction so a boss sitting on its phase gate does not weaken the conducted share (R4-A review S3).</param>
public readonly record struct DamageResult(
    bool Applied,
    float FinalDamage,
    bool IsCritical,
    bool TargetKilled,
    float DamageBeforeGate = 0f);

/// <summary>
/// Single owner of all damage calculation and health mutation (§4.4, §8.12, D11/D12).
/// Reads every formula coefficient from GameDataSet.BalanceConstants — zero hardcoded tuning numbers.
/// </summary>
/// <remarks>
/// Pipeline order (documented for §8.12): 1 validate · 2 offense (player: <c>(base + ATK)(1 + POW/k)</c>; enemy:
/// <c>attack_damage · enemy_damage_mult</c>), then the attacker's Weakened multiplier · 3 crit · 3b target Marked
/// multiplier · 4 frontal armor · 5 defense <c>K/(K+DEF)</c> — steps 2 to 5 are skipped for a
/// <see cref="DamageRequest.AlreadyFinal"/> request (a conducted share of a resolved hit, V66) · 6 shield absorption and
/// saturation · 7 apply, down to the target's health gate (<see cref="HealthComponent.DamageFloor"/>, V62) · 7b knockback
/// through the movement owner, unless the target is <see cref="StatusEffectKind.KnockbackImmune"/> · 8 publish the
/// damage the hit dealt (without the overflow a health gate kept out; a killing blow keeps its full amount).
/// </remarks>
public sealed class CombatResolver
{
    private readonly ActorRegistry _actors;
    private readonly EventBus _events;
    private readonly Random _rng;
    private readonly Func<Actor, Vector3, Vector3>? _moveActor;
    private readonly DerivedStats _stats;
    private readonly float _powerDivisor;
    private readonly float _critBase;
    private readonly float _critPerDexterity;
    private readonly float _critMax;
    private readonly float _critMultiplier;
    private readonly float _defenseConstant;
    private readonly float _markedDamageMult;
    private readonly float _weakenedDamageMult;

    /// <param name="moveActor">
    /// Movement owner used to push a hit actor by <see cref="DamageRequest.Knockback"/>: it receives the actor and the
    /// requested displacement and returns the collision-resolved position (KinematicController). Null disables knockback.
    /// </param>
    public CombatResolver(
        GameDataSet data,
        ActorRegistry actors,
        EventBus events,
        Random? rng = null,
        Func<Actor, Vector3, Vector3>? moveActor = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _rng = rng ?? new Random();
        _moveActor = moveActor;
        _stats = DerivedStats.FromData(data);
        _powerDivisor = data.GetConstant(BalanceKeys.PowerDivisor);
        _critBase = data.GetConstant(BalanceKeys.CritBase);
        _critPerDexterity = data.GetConstant(BalanceKeys.CritPerDexterity);
        _critMax = data.GetConstant(BalanceKeys.CritMax);
        _critMultiplier = data.GetConstant(BalanceKeys.CritMultiplier);
        _defenseConstant = data.GetConstant(BalanceKeys.DefenseConstant);
        _markedDamageMult = data.GetConstant(BalanceKeys.MarkedDamageBonusMult);
        _weakenedDamageMult = data.GetConstant(BalanceKeys.WeakenedDamageMult);
    }

    /// <summary>Default critical multiplier M (<c>crit_multiplier</c>), the base that stealth bonuses add to.</summary>
    public float DefaultCritMultiplier => _critMultiplier;

    /// <summary>
    /// Step 2 of the pipeline for <paramref name="source"/>: the offense-scaled damage before crit, armor and defense,
    /// Weakened included. The storm conduction scales from it when its lane struck nobody (V66).
    /// </summary>
    public float ComputeOutgoingDamage(
        Actor source,
        float baseDamage,
        DifficultyPresetDefinition difficulty,
        float attackerEquipAttackPower = 0f,
        float skillDamageMultiplier = 1f)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(difficulty);

        float d1;
        if (source.Faction == Faction.Player)
        {
            float power = source.Attributes is not null && source.ClassDef is not null
                ? source.Attributes.ComputeClassPower(source.ClassDef)
                : 0f;
            float totalAttack = attackerEquipAttackPower + _stats.StrengthAttackBonus(source.Attributes);
            d1 = (baseDamage + totalAttack) * skillDamageMultiplier * (1f + power / _powerDivisor);
        }
        else
        {
            float baseEnemyDmg = baseDamage > 0f ? baseDamage : (source.EnemyDef?.AttackDamage ?? 0f);
            d1 = baseEnemyDmg * difficulty.EnemyDamageMult;
        }

        return ApplyAttackerWeakness(source, d1);
    }

    public DamageResult Resolve(
        in DamageRequest req,
        double simulatedSeconds,
        DifficultyPresetDefinition difficulty,
        float attackerEquipAttackPower = 0f,
        float defenderEquipDefense = 0f)
    {
        var source = _actors.TryGet(req.Source);
        var target = _actors.TryGet(req.Target);
        if (source is null || target is null || target.Health is null)
            return new DamageResult(false, 0f, false, false);

        if (!target.Health.IsAlive || target.Health.IsInvulnerable(simulatedSeconds))
            return new DamageResult(false, 0f, false, false);

        if (source.Faction == target.Faction && target.Faction != Faction.Neutral)
            return new DamageResult(false, 0f, false, false);

        // 2–5. Scale the base into the hit, unless it is already a final amount (a conducted share, V66): then it
        // neither crits nor meets Weakened, Marked, frontal armor or defense again.
        bool isCrit = false;
        float d4 = req.AlreadyFinal
            ? req.BaseDamage
            : ScaleHit(in req, source, target, difficulty, attackerEquipAttackPower, defenderEquipDefense, out isCrit);

        // 6. Saturate & absorb active shields (a final amount too: the target's shield still soaks it)
        float afterShield = target.StatusEffects.AbsorbShieldDamage(MathF.Max(0f, d4));

        // 7. Apply damage down to the target's health gate (V62: the overflow below a boss's next phase threshold is
        // lost), then push the survivor through the movement owner (V12)
        float beforeGate = MathF.Max(0f, afterShield);
        float finalDamage = target.Health.ApplyDamageInternal(beforeGate);
        bool killed = !target.Health.IsAlive;
        Vector3 knockbackDisplacement = Vector3.Zero;
        bool pushed = !killed && TryApplyKnockback(target, req.Knockback, out knockbackDisplacement);

        // 8. Publish (a knockback-immune target reports no push, so presentation does not kick for one, V51)
        // Offensive hits break player stealth/invisibility so Invisible enables one stealth-crit opener, not permanent boss-blinding.
        if (!req.AlreadyFinal && source.Faction == Faction.Player && finalDamage > 0f)
            source.StatusEffects.RemoveKind(StatusEffectKind.Invisible);

        Vector3 reportedPush = target.StatusEffects.Has(StatusEffectKind.KnockbackImmune) ? Vector3.Zero : req.Knockback;
        bool heldByGate = finalDamage < beforeGate && !killed;
        _events.Publish(new DamageApplied(req.Source, req.Target, req.SkillId, finalDamage, isCrit, req.HitPoint, reportedPush,
            heldByGate));
        _events.Publish(new ActorHurt(req.Target.Index, req.HitPoint, finalDamage, isCrit));
        if (pushed)
            _events.Publish(new KnockbackApplied(req.Target, target.Position, knockbackDisplacement));
        if (killed)
            _events.Publish(new ActorKilled(req.Target.Index, target.Position, target.DefinitionId, target.Faction));

        return new DamageResult(true, finalDamage, isCrit, killed, beforeGate);
    }

    /// <summary>Steps 2 to 5 of the pipeline: offense and Weakened, crit, Marked, frontal armor and defense.</summary>
    private float ScaleHit(
        in DamageRequest req,
        Actor source,
        Actor target,
        DifficultyPresetDefinition difficulty,
        float attackerEquipAttackPower,
        float defenderEquipDefense,
        out bool isCrit)
    {
        // 2. Offensive base scaling (D11), then the attacker's Weakened status (V06)
        float d1 = ComputeOutgoingDamage(source, req.BaseDamage, difficulty, attackerEquipAttackPower, req.SkillDamageMultiplier);

        // 3. Critical strike (D11)
        isCrit = false;
        if (source.Faction == Faction.Player)
        {
            float dex = source.Attributes?.TotalDexterity ?? 0;
            float pCrit = req.GuaranteedCritWhenUndetected && !target.HasDetectedPlayer
                ? 1f
                : MathF.Min(_critMax, _critBase + _critPerDexterity * dex);

            isCrit = pCrit >= 1f || _rng.NextDouble() < pCrit;
        }

        float critMult = isCrit ? (req.CritMultiplierOverride ?? _critMultiplier) : 1f;
        float d2 = d1 * critMult;

        // 3b. Marked target damage amplification (Marca do Túmulo / Faro de Caçador / Dardo de Timbó)
        if (target.StatusEffects.Has(StatusEffectKind.Marked))
            d2 *= _markedDamageMult;

        // 4. Armored frontal sector reduction (e.g. Casca-Funda)
        float d3 = d2;
        if (!req.IgnoreFrontalArmor && target.FrontalArmorArcCos > -0.99f && target.FrontalDamageMult < 1f)
        {
            var toSource = source.Position - target.Position;
            toSource.Y = 0f;
            if (toSource.LengthSquared() > 1e-5f)
            {
                toSource.Normalize();
                var targetFwd = target.Forward;
                targetFwd.Y = 0f;
                if (targetFwd.LengthSquared() > 1e-5f)
                {
                    targetFwd.Normalize();
                    if (Vector3.Dot(targetFwd, toSource) >= target.FrontalArmorArcCos)
                        d3 *= target.FrontalDamageMult;
                }
            }
        }

        // 5. Defense mitigation (D11: K / (K + DEF); enemies have DEF = 0)
        if (target.Faction != Faction.Player)
            return d3;
        float totalDef = _stats.Defense(defenderEquipDefense, target.Attributes);
        return d3 * (_defenseConstant / (_defenseConstant + totalDef));
    }

    private float ApplyAttackerWeakness(Actor source, float damage) =>
        source.StatusEffects.Has(StatusEffectKind.Weakened) ? damage * _weakenedDamageMult : damage;

    /// <summary>
    /// Static props (neutral faction) never move, nor does an actor inside a knockback-immunity window (V51);
    /// everyone else is pushed with collision resolved.
    /// </summary>
    private bool TryApplyKnockback(Actor target, Vector3 knockback, out Vector3 displacement)
    {
        displacement = Vector3.Zero;
        knockback.Y = 0f;
        if (_moveActor is null || target.Faction == Faction.Neutral || knockback.LengthSquared() <= 1e-6f)
            return false;
        if (target.StatusEffects.Has(StatusEffectKind.KnockbackImmune))
            return false;

        Vector3 start = target.Position;
        Vector3 end = _moveActor(target, knockback);
        target.Position = end;
        displacement = end - start;
        return true;
    }
}
