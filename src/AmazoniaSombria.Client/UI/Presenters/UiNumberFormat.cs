using System.Globalization;
using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>
/// The one formatter for numbers shown to the player (decision V27): Brazilian decimal comma ("1,5 s") whatever the
/// operating system's culture, and units from <c>pt-BR.json</c> (<c>ui.unit.*</c>) rather than literals in C#.
/// </summary>
public sealed class UiNumberFormat
{
    private static readonly NumberFormatInfo BrazilianNumbers = CreateBrazilianNumbers();

    private const float SecondsPerMinute = 60f;

    private readonly ITextProvider _text;

    public UiNumberFormat(ITextProvider text)
    {
        _text = text ?? throw new ArgumentNullException(nameof(text));
    }

    /// <summary>Culture-independent pt-BR number rules: ',' for decimals, '.' for thousands, '-' for negatives.</summary>
    public static IFormatProvider Culture => BrazilianNumbers;

    public static string Integer(int value) => value.ToString(BrazilianNumbers);

    /// <summary>Up to one decimal, trailing zero dropped: 1.5 → "1,5", 2.0 → "2".</summary>
    public static string Decimal(float value) => value.ToString("0.#", BrazilianNumbers);

    /// <summary>Exactly one decimal: 2.0 → "2,0" (countdowns, where a jumping width would flicker).</summary>
    public static string Fixed1(float value) => value.ToString("0.0", BrazilianNumbers);

    /// <summary>Rounded to a whole number: 12.6 → "13".</summary>
    public static string Whole(float value) => value.ToString("0", BrazilianNumbers);

    /// <summary>Signed bonus: 2 → "+2", 1.5 → "+1,5", -3 → "-3".</summary>
    public static string Signed(float value) => value >= 0f ? "+" + Decimal(value) : Decimal(value);

    /// <summary>Minutes and seconds: 125 → "02:05".</summary>
    public static string Clock(int totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        return string.Concat(
            (totalSeconds / 60).ToString("00", BrazilianNumbers), ":", (totalSeconds % 60).ToString("00", BrazilianNumbers));
    }

    public string Seconds(float value) => Unit("ui.unit.seconds", Decimal(value));

    /// <summary>Seconds with exactly one decimal ("2,5 s"), for short live countdowns.</summary>
    public string SecondsFixed1(float value) => Unit("ui.unit.seconds", Fixed1(value));

    public string Meters(float value) => Unit("ui.unit.meters", Decimal(value));

    /// <summary>A duration given in seconds, shown in minutes: 1800 → "30 min", 90 → "1,5 min".</summary>
    public string Minutes(float seconds) => Unit("ui.unit.minutes", Decimal(seconds / SecondsPerMinute));

    public string Percent(int value) => Unit("ui.unit.percent", Integer(value));

    /// <summary>Signed percentage: 15 → "+15%", -10 → "-10%".</summary>
    public string SignedPercent(int value) => Unit("ui.unit.percent", value >= 0 ? "+" + Integer(value) : Integer(value));

    /// <summary>Formats a <c>pt-BR.json</c> template with the pt-BR number rules.</summary>
    public string Template(string key, params object[] args) => string.Format(BrazilianNumbers, _text.Get(key), args);

    private string Unit(string key, string number) => string.Format(BrazilianNumbers, _text.Get(key), number);

    private static NumberFormatInfo CreateBrazilianNumbers()
    {
        var info = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        info.NumberDecimalSeparator = ",";
        info.NumberGroupSeparator = ".";
        info.PercentDecimalSeparator = ",";
        info.PercentGroupSeparator = ".";
        return NumberFormatInfo.ReadOnly(info);
    }
}
