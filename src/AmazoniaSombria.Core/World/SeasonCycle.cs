using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// The global flood pulse: one continuous wave that carries the world through Cheia, Vazante, Estio and
/// Tormenta and back. Owns the water level offset every other system reads, so the igapó floods and
/// drains everywhere at once instead of per region.
/// </summary>
/// <remarks>
/// <para>The level is a cosine of the year rather than a value per season, so it never steps at a season
/// boundary: the water is already falling through Vazante and already climbing through Tormenta. The
/// peak sits at the middle of Cheia and the trough at the middle of Estio, which is what the season
/// names mean.</para>
///
/// <para>Modelled on the Amazonian flood pulse, where amplitude, duration and periodicity are what
/// maintain the floodplain ecosystem — the seasons are a terrain system here, not a palette swap.</para>
/// </remarks>
public sealed class SeasonCycle
{
    /// <summary>Year fraction where the water peaks: the middle of Cheia, the first of four seasons.</summary>
    private const float FloodPeakAtYear = 0.125f;

    /// <summary>Year fraction where rain peaks: the middle of Tormenta, the last of four seasons.</summary>
    private const float RainPeakAtYear = 0.875f;

    private readonly SeasonProfile _profile;
    private float _elapsedSeconds;

    public SeasonCycle(SeasonProfile profile, Season startSeason = Season.Cheia)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;

        // Start in the middle of the requested season rather than on its edge.
        _elapsedSeconds = ((int)startSeason + 0.5f) * profile.SeasonLengthSeconds;
        Recompute();
    }

    /// <summary>Multiplier on how fast the year runs. Debug commands use it to scrub seasons.</summary>
    public float TimeScale { get; set; } = 1f;

    /// <summary>
    /// Highest the water ever gets above the base level. The water mesh is built out to this shoreline
    /// so the flood has geometry to fill, and recedes by fading rather than by rebuilding.
    /// </summary>
    public float MaxWaterOffsetMetres => _profile.WaterAmplitudeMetres;

    /// <summary>Wetness the rain writes into the ground per second at full downpour.</summary>
    public float RainWetnessPerSecond => _profile.RainWetnessPerSecond;

    /// <summary>Position in the year, in [0, 1).</summary>
    public float NormalizedYear => (_elapsedSeconds / _profile.YearLengthSeconds) % 1f;

    /// <summary>The season the world is in now.</summary>
    public Season Current { get; private set; }

    /// <summary>How far through the current season, in [0, 1).</summary>
    public float SeasonProgress { get; private set; }

    /// <summary>
    /// Metres to add to the base water level. Positive in Cheia, negative in Estio, and always moving.
    /// </summary>
    public float WaterLevelOffsetMetres { get; private set; }

    /// <summary>Downpour strength in [0, 1]: a bump centred on Tormenta that spills into Cheia.</summary>
    public float RainIntensity { get; private set; }

    /// <summary>True while the water is climbing rather than falling, for cues and dialogue.</summary>
    public bool WaterIsRising { get; private set; }

    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
            return;

        _elapsedSeconds += deltaSeconds * TimeScale;
        if (_elapsedSeconds >= _profile.YearLengthSeconds)
            _elapsedSeconds %= _profile.YearLengthSeconds;

        Recompute();
    }

    /// <summary>Jumps to the middle of a season. For debug commands and for restoring a save.</summary>
    public void SetSeason(Season season)
    {
        _elapsedSeconds = ((int)season + 0.5f) * _profile.SeasonLengthSeconds;
        Recompute();
    }

    /// <summary>Restores an exact position in the year, in [0, 1).</summary>
    public void SetNormalizedYear(float normalized)
    {
        _elapsedSeconds = Math.Clamp(normalized, 0f, 0.999999f) * _profile.YearLengthSeconds;
        Recompute();
    }

    private void Recompute()
    {
        float year = NormalizedYear;

        int index = (int)(year * 4f);
        Current = (Season)Math.Clamp(index, 0, 3);
        SeasonProgress = year * 4f - index;

        float floodPhase = (year - FloodPeakAtYear) * MathHelper.TwoPi;
        WaterLevelOffsetMetres = MathF.Cos(floodPhase) * _profile.WaterAmplitudeMetres;

        // Derivative of the cosine: negative slope means the level is still climbing towards the peak.
        WaterIsRising = MathF.Sin(floodPhase) < 0f;

        float rainPhase = (year - RainPeakAtYear) * MathHelper.TwoPi;
        float bump = MathF.Cos(rainPhase);
        RainIntensity = bump <= 0f ? 0f : bump * bump * bump;
    }
}
