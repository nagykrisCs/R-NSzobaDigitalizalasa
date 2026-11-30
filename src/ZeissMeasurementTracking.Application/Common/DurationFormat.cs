namespace ZeissMeasurementTracking.Application.Common;

/// <summary>Időtartamok egységes, olvasható megjelenítése (pl. "1 nap 02:15:00").</summary>
public static class DurationFormat
{
    public static string Format(TimeSpan? value)
    {
        if (value is not TimeSpan span) return "—";
        var sign = span < TimeSpan.Zero ? "-" : "";
        span = span.Duration();
        return span.Days > 0
            ? $"{sign}{span.Days} nap {span:hh\\:mm\\:ss}"
            : $"{sign}{span:hh\\:mm\\:ss}";
    }
}
