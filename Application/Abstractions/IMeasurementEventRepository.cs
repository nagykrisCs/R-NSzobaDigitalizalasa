using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>A nyers START/END események tárolója (eseménynapló).</summary>
public interface IMeasurementEventRepository
{
    Task AddAsync(MeasurementEvent measurementEvent, CancellationToken ct = default);

    /// <summary>
    /// Létezik-e már ugyanez az esemény (típus + DMC + gép + teljes időpont)?
    /// Ez a duplikáció elleni fő védelem, újraindítás után is (az adatbázisban egyedi index is védi).
    /// </summary>
    Task<bool> ExistsAsync(MeasurementEventType type, string dmcId, string machineId, DateTime eventTime, CancellationToken ct = default);

    /// <summary>Az adott forrásfájlból utoljára rögzített esemény (az ismételt fájltartalom felismeréséhez).</summary>
    Task<MeasurementEvent?> GetLatestFromSourceAsync(string sourceFile, CancellationToken ct = default);

    Task<IReadOnlyList<MeasurementEvent>> GetRecentAsync(int count, CancellationToken ct = default);
}
