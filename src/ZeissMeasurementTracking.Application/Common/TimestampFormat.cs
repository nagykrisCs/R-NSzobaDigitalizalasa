using System.Globalization;

namespace ZeissMeasurementTracking.Application.Common;

/// <summary>
/// A rendszerben elfogadott dátum-idő formátumok egy helyen, hogy a konzol és az
/// importerek ugyanúgy értelmezzék az időpontokat. Az első formátum a CALYPSO-mintának felel meg.
/// </summary>
public static class TimestampFormat
{
    public const string Display = "yyyy.MM.dd HH:mm:ss";

    private static readonly string[] AcceptedFormats =
    [
        "yyyy.MM.dd HH:mm:ss",
        "yyyy.MM.dd HH:mm",
        "yyyy.MM.dd. HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-ddTHH:mm:ss"
    ];

    public static string AcceptedFormatsDescription => string.Join(" | ", AcceptedFormats);

    public static bool TryParse(string? text, out DateTime value) =>
        DateTime.TryParseExact(text?.Trim(), AcceptedFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out value);

    public static string Format(DateTime? value) =>
        value?.ToString(Display, CultureInfo.InvariantCulture) ?? "—";
}
