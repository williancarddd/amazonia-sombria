using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

public enum DayPhase
{
    ClearDay,
    Dusk,
    DeepNight,
}

/// <summary>
/// A change a mission asks of the player's local clock (V03, V103): show <see cref="Hour"/> (null keeps the current
/// target) and either stay there (<see cref="Stay"/>) or rejoin the world clock once it is reached. The world clock is
/// never held or moved by a request, so a mission can run beside other players' own time of day.
/// </summary>
public readonly record struct TimeOfDayRequest(float? Hour, bool Stay)
{
    /// <summary>The encounter's period: this player's view and the encounter rules stay at <paramref name="hour"/>.</summary>
    public static TimeOfDayRequest LocalAt(float hour) => new(hour, Stay: true);

    /// <summary>Goes through <paramref name="hour"/> (dawn after the last wave), then follows the world clock again.</summary>
    public static TimeOfDayRequest LocalThenWorld(float hour) => new(hour, Stay: false);

    /// <summary>Ends the local period: the view returns to the world clock.</summary>
    public static TimeOfDayRequest FollowWorld => new(null, Stay: false);
}

/// <summary>
/// Clock hour of every named period a mission can impose (`missions.forced_time_of_day`) or restore
/// (`"time_on_complete"` in `world_behavior_json`), read from balance_constants `time_of_day_&lt;period&gt;_hour`.
/// Each hour is authored to land in its period's <see cref="DayPhase"/> (dusk in Boca da Noite, night in Breu); a
/// content test checks the seed against the palette, so a regrade cannot silently move a period to another phase.
/// </summary>
public sealed class TimeOfDayPeriods
{
    /// <summary>Every period id the content may use.</summary>
    public static IReadOnlyList<string> Names { get; } = ["day", "dawn", "dusk", "night", "mist", "storm"];

    private readonly Dictionary<string, float> _hours;

    private TimeOfDayPeriods(Dictionary<string, float> hours) => _hours = hours;

    /// <summary>Reads the hour of every period; a missing constant fails here, at session start.</summary>
    public static TimeOfDayPeriods FromBalance(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var hours = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (string period in Names)
            hours[period] = data.GetConstant(ConstantId(period));
        return new TimeOfDayPeriods(hours);
    }

    public static string ConstantId(string period) => $"time_of_day_{period}_hour";

    public bool IsKnown(string? period) => period is not null && _hours.ContainsKey(period);

    public float HourOf(string period) =>
        _hours.TryGetValue(period, out float hour)
            ? hour
            : throw new InvalidDataException($"Unknown time-of-day period '{period}'.");
}

/// <summary>
/// Day/night cycle and canonical sun/moon lighting vectors (600-second cycle). Two clocks live here (V103): the
/// <b>world clock</b>, which always runs and is what a save or a server would share, and the <b>view clock</b> that the
/// lighting shows. The view follows the world clock unless a mission imposes a local period
/// (<see cref="Apply"/>); it then travels forward to that hour at <see cref="LocalBlendHoursPerSecond"/> and stays
/// there. <see cref="GameplayHours"/> is the hour the encounter rules (the Breu) read.
/// </summary>
public sealed class TimeOfDay
{
    public const float DayLengthSeconds = 600f;
    private const float ArrivalToleranceSeconds = 0.01f;
    private const float SunDeclinationZ = -0.45f;
    private const float MinLightElevation = 0.12f;

    /// <summary>
    /// Overcast, desaturated dread palette (D44): the canopy keeps the forest floor in permanent shade, so even noon
    /// reads as a humid grey-green gloom instead of open daylight. <c>Night</c> is authored per key rather than being
    /// inferred from the ambient brightness, so the phase thresholds survive any future regrade of these colours.
    /// </summary>
    private static readonly (float T, Vector3 Top, Vector3 Bottom, Vector3 Ambient, float Night)[] PaletteKeys =
    [
        (0.00f, Rgb(24, 34, 54),  Rgb(48, 64, 88),    Rgb(118, 134, 158), 1.00f),
        (0.10f, Rgb(24, 34, 54),  Rgb(48, 64, 88),    Rgb(118, 134, 158), 1.00f),
        (0.15f, Rgb(32, 44, 66),  Rgb(72, 80, 98),    Rgb(132, 144, 162), 0.78f),
        (0.20f, Rgb(44, 62, 84),  Rgb(136, 110, 92),  Rgb(146, 140, 134), 0.30f),
        (0.24f, Rgb(68, 106, 132), Rgb(148, 162, 156), Rgb(212, 216, 204), 0.06f),
        (0.28f, Rgb(76, 118, 146), Rgb(158, 174, 168), Rgb(236, 240, 228), 0.00f),
        (0.70f, Rgb(76, 118, 146), Rgb(158, 174, 168), Rgb(236, 240, 228), 0.00f),
        (0.75f, Rgb(66, 94, 112), Rgb(154, 140, 122), Rgb(196, 190, 178), 0.08f),
        (0.80f, Rgb(38, 44, 66),  Rgb(124, 88, 72),   Rgb(140, 128, 128), 0.34f),
        (0.86f, Rgb(30, 40, 62),  Rgb(70, 74, 94),    Rgb(130, 142, 160), 0.80f),
        (0.92f, Rgb(24, 34, 54),  Rgb(48, 64, 88),    Rgb(118, 134, 158), 1.00f),
        (1.00f, Rgb(24, 34, 54),  Rgb(48, 64, 88),    Rgb(118, 134, 158), 1.00f),
    ];

    private float _worldSeconds;
    private float _viewSeconds;
    private float? _localSeconds;
    private bool _rejoinWorld;

    public float TimeScale { get; set; } = 1f;

    /// <summary>How fast the view travels to a local period or back to the world clock, in clock hours per real second.</summary>
    public float LocalBlendHoursPerSecond { get; set; } = 4f;

    /// <summary>True while a mission imposes a local period on the view (V103); the world clock keeps running.</summary>
    public bool HasLocalPeriod => _localSeconds is not null;

    /// <summary>
    /// Biome atmosphere (§8.20.11) applied on top of the cycle: tints fog, sun and ambient light and scales the fog
    /// distance. The night factor and the sky stay the cycle's own, so dawn and dusk are the same in every biome.
    /// </summary>
    public AtmosphereState Atmosphere
    {
        get => _atmosphere;
        set
        {
            _atmosphere = value;
            RecalculateLighting();
        }
    }

    private AtmosphereState _atmosphere = AtmosphereState.Neutral;

    /// <summary>The view clock the lighting shows, as a fraction of the day.</summary>
    public float NormalizedTime => (_viewSeconds / DayLengthSeconds) % 1f;

    /// <summary>The hour the lighting shows (HUD clock).</summary>
    public float Hours => NormalizedTime * 24f;

    /// <summary>The shared world clock hour: what a save stores and what a server would broadcast.</summary>
    public float WorldHours => _worldSeconds / DayLengthSeconds * 24f;

    /// <summary>
    /// The hour the encounter rules read (is it the Breu?): the mission's period the moment it is imposed, with no
    /// visual travel time, otherwise the world clock.
    /// </summary>
    public float GameplayHours => _localSeconds is { } local ? local / DayLengthSeconds * 24f : WorldHours;

    public float NightFactor { get; private set; }
    public bool SunIsUp { get; private set; } = true;

    public Vector3 SkyTopColor { get; private set; }
    public Vector3 SkyBottomColor { get; private set; }
    public Vector3 AmbientColor { get; private set; } = Vector3.One;
    public Vector3 SunLightColor { get; private set; } = Vector3.One;
    public Vector3 FogColor { get; private set; }
    public float FogStart { get; private set; } = 68f;
    public float FogEnd { get; private set; } = 172f;

    public Vector3 LightDirection { get; private set; } = Vector3.Normalize(new Vector3(0.4f, 0.8f, -0.4f));
    public Vector3 SunVisualDirection { get; private set; } = Vector3.Normalize(new Vector3(0.4f, 0.8f, -0.4f));
    public Vector3 MoonVisualDirection { get; private set; } = Vector3.Normalize(new Vector3(-0.4f, -0.8f, 0.4f));

    public DayPhase CurrentPhase => PhaseFromNight(NightFactor);

    /// <summary>
    /// The phase the cycle shows at <paramref name="hour"/>, computed without moving any clock or recomputing any
    /// lighting (pure): the simulation asks "is it the Breu?" every step with it.
    /// </summary>
    public static DayPhase PhaseAtHour(float hour)
    {
        float wrapped = ((hour % 24f) + 24f) % 24f;
        SamplePalette(wrapped / 24f, out _, out _, out _, out float night);
        return PhaseFromNight(Math.Clamp(night, 0f, 1f));
    }

    private static DayPhase PhaseFromNight(float night) =>
        night >= 0.65f ? DayPhase.DeepNight :
        night >= 0.25f ? DayPhase.Dusk :
        DayPhase.ClearDay;

    public string FormattedTime
    {
        get
        {
            float totalHours = Hours;
            int hours = (int)totalHours;
            int minutes = (int)((totalHours - hours) * 60f);
            return $"{hours:D2}:{minutes:D2}";
        }
    }

    public TimeOfDay(float startHour = 10.5f)
    {
        SetHour(startHour);
    }

    /// <summary>
    /// Jumps both clocks to <paramref name="hour"/> (a debug showcase). A local period stays as it is, so the view
    /// travels back to it: a jump never ends a mission period behind <see cref="AmazoniaSombria.Core.Missions.MissionClock"/>'s back.
    /// </summary>
    public void SetHour(float hour)
    {
        float wrapped = ((hour % 24f) + 24f) % 24f;
        _worldSeconds = _viewSeconds = (wrapped / 24f) * DayLengthSeconds;
        RecalculateLighting();
    }

    /// <summary>Imposes, passes through or ends the mission's local period; the world clock is not touched.</summary>
    public void Apply(in TimeOfDayRequest request)
    {
        if (request.Hour is { } hour)
        {
            float wrapped = ((hour % 24f) + 24f) % 24f;
            _localSeconds = (wrapped / 24f) * DayLengthSeconds;
            _rejoinWorld = !request.Stay;
        }
        else
        {
            _localSeconds = null;
            _rejoinWorld = false;
        }
    }

    public void Update(float deltaSeconds)
    {
        _worldSeconds = Wrap(_worldSeconds + deltaSeconds * TimeScale);

        float target = _localSeconds ?? _worldSeconds;
        float delta = Wrap(target - _viewSeconds);
        // A view a hair ahead of its target is caught up, not a full day behind it.
        if (delta < ArrivalToleranceSeconds || delta > DayLengthSeconds - ArrivalToleranceSeconds)
            delta = 0f;

        float step = MathF.Max(0f, LocalBlendHoursPerSecond) * (DayLengthSeconds / 24f) * deltaSeconds;
        if (delta <= step)
        {
            _viewSeconds = target;
            if (_rejoinWorld && _localSeconds is not null)
            {
                _localSeconds = null;
                _rejoinWorld = false;
            }
        }
        else
        {
            _viewSeconds = Wrap(_viewSeconds + step);
        }

        RecalculateLighting();
    }

    private static float Wrap(float seconds)
    {
        float wrapped = seconds % DayLengthSeconds;
        return wrapped < 0f ? wrapped + DayLengthSeconds : wrapped;
    }

    private void RecalculateLighting()
    {
        float tod = NormalizedTime;
        SamplePalette(tod, out var top, out var bottom, out var amb, out float night);

        SkyTopColor = top;
        SkyBottomColor = bottom;
        NightFactor = Math.Clamp(night, 0f, 1f);
        float nightAmbientBoost = 1f + 0.18f * NightFactor;
        AmbientColor = Vector3.Clamp(amb * _atmosphere.AmbientTint * nightAmbientBoost, Vector3.Zero, Vector3.One);
        // Lift daytime and moonlit night fog so the Breu stays atmospheric without blinding the player.
        FogColor = Vector3.Lerp(bottom, Vector3.One, MathHelper.Lerp(0.18f, 0.16f, NightFactor)) * _atmosphere.FogTint;
        SunLightColor = Vector3.Lerp(Rgb(255, 250, 232), Rgb(152, 174, 212), NightFactor) * _atmosphere.SunTint;
        FogStart = MathHelper.Lerp(68f, 60f, NightFactor) * _atmosphere.FogDistanceMult;
        FogEnd = MathHelper.Lerp(172f, 160f, NightFactor) * _atmosphere.FogDistanceMult;

        float arc = (tod - 0.25f) * MathHelper.TwoPi;
        var sunDir = Vector3.Normalize(new Vector3(MathF.Cos(arc), MathF.Sin(arc), SunDeclinationZ));
        SunVisualDirection = sunDir;
        MoonVisualDirection = -sunDir;

        SunIsUp = sunDir.Y >= -0.05f;
        var activeDir = SunIsUp ? sunDir : MoonVisualDirection;
        if (activeDir.Y < MinLightElevation)
            activeDir = Vector3.Normalize(new Vector3(activeDir.X, MinLightElevation, activeDir.Z));

        LightDirection = activeDir;
    }

    private static void SamplePalette(float t, out Vector3 top, out Vector3 bottom, out Vector3 ambient, out float night)
    {
        for (int i = 0; i < PaletteKeys.Length - 1; i++)
        {
            var a = PaletteKeys[i];
            var b = PaletteKeys[i + 1];
            if (t >= a.T && t <= b.T)
            {
                float k = b.T > a.T ? (t - a.T) / (b.T - a.T) : 0f;
                top = Vector3.Lerp(a.Top, b.Top, k);
                bottom = Vector3.Lerp(a.Bottom, b.Bottom, k);
                ambient = Vector3.Lerp(a.Ambient, b.Ambient, k);
                night = MathHelper.Lerp(a.Night, b.Night, k);
                return;
            }
        }
        var last = PaletteKeys[^1];
        top = last.Top;
        bottom = last.Bottom;
        ambient = last.Ambient;
        night = last.Night;
    }

    private static Vector3 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);
}
