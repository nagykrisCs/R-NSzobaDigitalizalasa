namespace ZeissMeasurementTracking.Domain.ValueObjects;

/// <summary>
/// Egy mérés kiszámított időtartamai. Ha bármelyik szükséges időbélyeg hiányzik,
/// az adott időtartam <c>null</c> – szándékosan NEM nulla, mert a "nem tudjuk" és a
/// "0 perc" két teljesen különböző dolog.
/// </summary>
public sealed record ProcessDurations(
    TimeSpan? RegistrationToArrival,   // T1–T2
    TimeSpan? WaitingAndPreparation,   // T2–T3
    TimeSpan? MeasurementCycle,        // T3–T4
    TimeSpan? PostMeasurementDelay,    // T4–T5
    TimeSpan? TotalLeadTime)           // T1–T5
{
    /// <summary>
    /// Nem mérési (veszteség-jellegű) idő: teljes átfutás mínusz tényleges mérési ciklusidő.
    /// A nullable TimeSpan kivonása automatikusan null, ha bármelyik operandus null.
    /// </summary>
    public TimeSpan? NonMeasurementTime => TotalLeadTime - MeasurementCycle;
}
