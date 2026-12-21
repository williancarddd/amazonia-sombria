using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>
/// Camera trauma, directional kicks and hit-stop for gameplay events (§8.26): the decisions only, through the
/// <see cref="ICameraFeedback"/> port and a hit-stop callback, so they are testable without a GPU. Owned by
/// <see cref="FeedbackDirector"/>, the single owner of event → game feel (§4.4, V37).
/// </summary>
/// <remarks>
/// Only hits the player takes part in freeze the game or shake the view (R4-N1): an escort hunter striking the
/// collector 35 m away must not stall the player's inputs. A hit fully soaked by a shield shakes nothing (V8 N2); what
/// "fully soaked" means is <see cref="HurtsTarget"/>, the one rule shared with the hurt flash, the damage number and
/// the hurt animations. The camera kick of a push belongs to the hit (<see cref="OnDamage"/>); the push itself only
/// raises dust, so a knockback never kicks the view twice. The trauma and kick magnitudes are presentation presets
/// (D16); every hit-stop duration comes from <see cref="HitStopTuning"/> (balance_constants, read once, V67).
/// </remarks>
public sealed class CombatFeel
{
    /// <summary><c>hit_weight</c> tag of the weapons that land with a heavy thud (items.effect_json).</summary>
    public const string HeavyHitWeight = "heavy";

    // Camera trauma, in [0, 1].
    private const float HitTrauma = 0.28f;
    private const float CriticalHitTrauma = 0.55f;
    private const float MinWeightTraumaScale = 0.55f;
    private const float HeavySwingTrauma = 0.16f;
    private const float HeavyProjectileLaunchTrauma = 0.11f;
    private const float HeavyProjectileHitTrauma = 0.24f;
    private const float HeavyProjectileMissTrauma = 0.13f;
    private const float ZoneSpawnTrauma = 0.14f;
    private const float LineStrikeHitTrauma = 0.42f;
    private const float LineStrikeMissTrauma = 0.24f;
    private const float ConductionTrauma = 0.58f;
    private const float RespecTrauma = 0.24f;
    private const float AshRiteTrauma = 0.18f;

    // Directional kicks, in metres.
    private const float KnockbackKickMeters = 0.09f;
    private const float CriticalKnockbackKickMeters = 0.16f;
    private const float SwingKickMeters = 0.05f;
    private const float HeavySwingKickMeters = 0.12f;
    private const float LaunchRecoilKickMeters = 0.04f;
    private const float HeavyLaunchRecoilKickMeters = 0.09f;
    private const float HeavyProjectileHitKickMeters = 0.10f;
    private const float HeavyProjectileMissKickMeters = 0.05f;
    private const float LineStrikeKickMeters = 0.14f;

    private readonly ICameraFeedback _camera;
    private readonly Action<float> _triggerHitStop;
    private readonly HitStopTuning _hitStop;
    private readonly Func<ActorId?> _playerId;
    private readonly Func<bool, float> _weaponHitStopMultiplier;

    /// <param name="hitStop">The hit-stop durations (balance_constants), read once by the caller.</param>
    /// <param name="weaponHitStopMultiplier">
    /// Hit-stop scale of the player's equipped weapon (argument: basic attack?), <see cref="HitStopTuning.WeaponMultiplier"/>.
    /// </param>
    public CombatFeel(
        ICameraFeedback camera,
        Action<float> triggerHitStop,
        in HitStopTuning hitStop,
        Func<ActorId?> playerId,
        Func<bool, float> weaponHitStopMultiplier)
    {
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        _triggerHitStop = triggerHitStop ?? throw new ArgumentNullException(nameof(triggerHitStop));
        _playerId = playerId ?? throw new ArgumentNullException(nameof(playerId));
        _weaponHitStopMultiplier = weaponHitStopMultiplier ?? throw new ArgumentNullException(nameof(weaponHitStopMultiplier));
        _hitStop = hitStop;
    }

    /// <summary>True when the player dealt or took the hit; only those hits stop time or shake the view.</summary>
    public bool InvolvesPlayer(ActorId source, ActorId target)
    {
        ActorId? player = _playerId();
        return player is { } p && (source == p || target == p);
    }

    public bool IsPlayer(ActorId actor) => _playerId() is { } p && actor == p;

    /// <summary>
    /// The hit took health: it plays the hurt animation, flashes the sprite, shows its number and may shake the view.
    /// A hit a shield soaked entirely (nothing left after absorption) does none of that and shows a shield glint
    /// instead (V8 N2). The actor views gate their hurt animation on this same rule (<c>Amount &gt; 0</c>).
    /// </summary>
    public static bool HurtsTarget(in DamageApplied e) => e.Amount > 0f;

    /// <summary>Hit-stop, trauma and the push kick of a hit the player takes part in and that hurt (<see cref="HurtsTarget"/>).</summary>
    public void OnDamage(in DamageApplied e)
    {
        if (!HurtsTarget(e) || !InvolvesPlayer(e.Source, e.Target))
            return;

        float weightMult = IsPlayer(e.Source) ? _weaponHitStopMultiplier(e.SkillId is null) : 1.0f;
        if (weightMult > 0f)
            _triggerHitStop(_hitStop.BaseSeconds * weightMult * (e.IsCritical ? _hitStop.CriticalMult : 1.0f));

        _camera.AddTrauma(e.IsCritical ? CriticalHitTrauma : HitTrauma * MathF.Max(MinWeightTraumaScale, weightMult));
        if (e.Knockback.LengthSquared() > 1e-4f)
            _camera.AddDirectionalKick(e.Knockback, e.IsCritical ? CriticalKnockbackKickMeters : KnockbackKickMeters);
    }

    public void OnBasicAttackResolved(in BasicAttackResolved e)
    {
        if (!IsPlayer(e.Attacker))
            return;

        bool heavy = string.Equals(e.HitWeight, HeavyHitWeight, StringComparison.OrdinalIgnoreCase);
        _camera.AddDirectionalKick(e.Direction, heavy ? HeavySwingKickMeters : SwingKickMeters);
        if (heavy)
            _camera.AddTrauma(HeavySwingTrauma);
    }

    public void OnProjectileLaunched(in PlayerProjectileLaunched e, bool heavyProjectile)
    {
        if (!IsPlayer(e.Attacker))
            return;

        _camera.AddDirectionalKick(-e.Direction, heavyProjectile ? HeavyLaunchRecoilKickMeters : LaunchRecoilKickMeters);
        if (heavyProjectile)
            _camera.AddTrauma(HeavyProjectileLaunchTrauma);
    }

    public void OnProjectileImpacted(in PlayerProjectileImpacted e, bool heavyProjectile)
    {
        if (!heavyProjectile || !IsPlayer(e.Attacker))
            return;

        _camera.AddTrauma(e.HitTarget ? HeavyProjectileHitTrauma : HeavyProjectileMissTrauma);
        _camera.AddDirectionalKick(e.Direction, e.HitTarget ? HeavyProjectileHitKickMeters : HeavyProjectileMissKickMeters);
    }

    public void OnZoneSpawned(in AbilityZoneSpawned e)
    {
        if (IsPlayer(e.Caster))
            _camera.AddTrauma(ZoneSpawnTrauma);
    }

    public void OnLineStruck(in AbilityLineStruck e)
    {
        if (!IsPlayer(e.Caster))
            return;

        Vector3 dir = new(e.Direction.X, 0f, e.Direction.Z);
        dir = dir.LengthSquared() > 1e-5f ? Vector3.Normalize(dir) : Vector3.UnitZ;
        bool hit = e.HitPoints is { Length: > 0 };
        if (hit)
            _triggerHitStop(_hitStop.BaseSeconds * _hitStop.LineStrikeMult);
        _camera.AddTrauma(hit ? LineStrikeHitTrauma : LineStrikeMissTrauma);
        _camera.AddDirectionalKick(dir, LineStrikeKickMeters);
    }

    public void OnZoneConducted(in AbilityZoneConducted e)
    {
        if (!IsPlayer(e.Caster))
            return;

        _triggerHitStop(_hitStop.BaseSeconds * _hitStop.ConductionMult);
        _camera.AddTrauma(ConductionTrauma);
    }

    public void OnRespecPerformed() => _camera.AddTrauma(RespecTrauma);

    public void OnAshRitePerformed() => _camera.AddTrauma(AshRiteTrauma);
}
