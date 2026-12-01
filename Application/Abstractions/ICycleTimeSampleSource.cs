namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>Egy lezárt mérés ciklusideje. A MachineId null, ha a forrás nem tárolja a gépet.</summary>
public sealed record CycleTimeSample(string PartKey, string? MachineId, TimeSpan CycleTime);

/// <summary>
/// Ciklusidő-minták forrása. Most kettő van: a vállalati ciklusidő-adatbázis (exportból) és a saját
/// előzmények. POLIMORFIZMUS: a becslő nem tudja, honnan jönnek a minták – később egy közvetlen
/// SQL Server-es forrás is csak egy újabb megvalósítás lesz.
/// </summary>
public interface ICycleTimeSampleSource
{
    /// <summary>Megjelenítendő név (pl. "Ciklusidő-adatbázis", "Saját előzmények").</summary>
    string Name { get; }

    /// <summary>Elsőbbség: kisebb szám = előrébb. Azonos specifikusságú szinten ez dönt.</summary>
    int Priority { get; }

    Task<IReadOnlyList<CycleTimeSample>> GetSamplesAsync(CancellationToken ct = default);
}
