using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;

/// <summary>
/// START/ZARAS események fogadása: dátum-kikövetkeztetés, duplikációszűrés, párosítás és tartós mentés.
/// A fájlfigyelő (Infrastructure) csak ezt az interfészt látja.
/// </summary>
public interface ICalypsoEventIngestionService
{
    /// <summary>
    /// Egy fájltartalom eseményeinek feldolgozása. Ha kivételt dob (pl. adatbázis-hiba), a hívónak
    /// MEG KELL TARTANIA a fájlt és később újra kell próbálnia. Az újrapróbálás biztonságos
    /// (idempotens): a már elmentett események duplikátumként kerülnek felismerésre.
    /// </summary>
    Task<IngestionResult> IngestAsync(CalypsoFileSnapshot snapshot, CancellationToken ct = default);

    Task<IReadOnlyList<MeasurementEventDto>> GetRecentEventsAsync(int count, CancellationToken ct = default);
}
