namespace ZeissMeasurementTracking.Domain.ValueObjects;

/// <summary>
/// Ciklusidő-minták statisztikája (értékobjektum).
///
/// A várható ciklusidő (Expected) az ÁTLAG, a kiugró értékek nélkül. Kiugró érték az, ami a medián
/// harmadánál kisebb vagy háromszorosánál nagyobb (pl. megszakított mérés, elfelejtett ZARAS) –
/// ezek egy sima átlagot nagyon el tudnának húzni.
/// </summary>
public sealed record CycleTimeStatistics(int SampleCount, int UsedSampleCount, TimeSpan Expected, TimeSpan Median, TimeSpan Minimum, TimeSpan Maximum)
{
    public const double OutlierFactor = 3.0;

    /// <summary>Statisztika számítása; null, ha nincs egyetlen pozitív minta sem.</summary>
    public static CycleTimeStatistics? From(IEnumerable<TimeSpan> samples)
    {
        var values = samples.Where(s => s > TimeSpan.Zero).Select(s => s.Ticks).Order().ToArray();
        if (values.Length == 0) return null;

        var median = MedianOf(values);
        var used = values.Where(v => v >= median / OutlierFactor && v <= median * OutlierFactor).ToArray();
        if (used.Length == 0) used = values;   // elméletileg nem fordulhat elő (a medián mindig benne van)

        return new CycleTimeStatistics(
            values.Length,
            used.Length,
            TimeSpan.FromTicks((long)used.Average()),
            TimeSpan.FromTicks((long)median),
            TimeSpan.FromTicks(values[0]),
            TimeSpan.FromTicks(values[^1]));
    }

    private static double MedianOf(long[] sorted) =>
        sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2.0;
}
