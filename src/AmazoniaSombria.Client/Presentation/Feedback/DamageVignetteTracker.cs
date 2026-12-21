namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>
/// Tracks the subtle crimson screen-edge vignette intensity while the protagonist is under attack or recently hurt
/// (§8.26, D16). Kept GPU-free so it can be unit-tested without a graphics device.
/// </summary>
public sealed class DamageVignetteTracker
{
    public const float NormalHitIntensity = 0.78f;
    public const float CriticalHitIntensity = 1.0f;
    public const float SustainedBaseIntensity = 0.36f;
    public const float SustainedPulseAmplitude = 0.08f;
    public const float SustainedPulseFrequencyHz = 1.15f;
    public const float RecentHitHoldSeconds = 2.2f;
    public const float HitDecayRate = 1.5f;
    public const float SustainedFadeInRate = 2.4f;
    public const float SustainedFadeOutRate = 0.9f;

    private float _hitPulse;
    private float _recentHitRemaining;
    private float _sustained;
    private float _pulsePhase;

    /// <summary>Normalised [0, 1] strength of the under-attack screen vignette.</summary>
    public float Intensity
    {
        get
        {
            float sustainedLevel = _sustained * (SustainedBaseIntensity + SustainedPulseAmplitude * MathF.Sin(_pulsePhase));
            return Math.Clamp(MathF.Max(_hitPulse, sustainedLevel), 0f, 1f);
        }
    }

    public void OnPlayerHit(bool isCritical)
    {
        _hitPulse = MathF.Max(_hitPulse, isCritical ? CriticalHitIntensity : NormalHitIntensity);
        _recentHitRemaining = RecentHitHoldSeconds;
    }

    public void Update(float dt, bool underAttack)
    {
        if (dt <= 0f)
            return;

        _hitPulse = MathF.Max(0f, _hitPulse - HitDecayRate * dt);
        _recentHitRemaining = MathF.Max(0f, _recentHitRemaining - dt);

        bool active = underAttack || _recentHitRemaining > 0f;
        if (active)
            _sustained = MathF.Min(1f, _sustained + SustainedFadeInRate * dt);
        else
            _sustained = MathF.Max(0f, _sustained - SustainedFadeOutRate * dt);

        if (_sustained > 0f)
            _pulsePhase = (_pulsePhase + dt * MathF.Tau * SustainedPulseFrequencyHz) % MathF.Tau;
        else
            _pulsePhase = 0f;
    }

    public void Clear()
    {
        _hitPulse = 0f;
        _recentHitRemaining = 0f;
        _sustained = 0f;
        _pulsePhase = 0f;
    }
}
