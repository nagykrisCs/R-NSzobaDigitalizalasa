using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Common;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Exceptions;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Application.UseCases.Measurements;

/// <summary>
/// A használati esetek megvalósítása. Feladata a "koordináció": betölt, a domain objektumra
/// bízza a szabályokat, ment, és DTO-t ad vissza. Maga az üzleti szabály (sorrend, prioritás,
/// időtartam-számítás) a Measurement entitásban van – így nem duplikálódik.
///
/// A függőségeket a konstruktor kapja (Dependency Injection), interfészként – ezért a
/// szolgáltatás tesztelhető, és nem tud a tárolás módjáról (JSON-fájl, később SQL Server).
/// </summary>
public sealed class MeasurementService : IMeasurementService
{
    /// <summary>Ennyivel lehet egy időbélyeg a jövőben (órák közötti kisebb eltérések miatt).</summary>
    private static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    private readonly IMeasurementRepository _repository;
    private readonly TimeProvider _timeProvider;

    public MeasurementService(
        IMeasurementRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<MeasurementDto> CreateAsync(CreateMeasurementRequest request, CancellationToken ct = default)
    {
        var measurement = BuildMeasurement(request);
        await _repository.AddAsync(measurement, ct);
        await _repository.SaveChangesAsync(ct);
        return MeasurementDto.FromEntity(measurement);
    }

    public async Task<MeasurementDto> RecordTimestampAsync(int id, TimestampType type, DateTime value, CancellationToken ct = default)
    {
        EnsureNotInFuture(type, value);
        var measurement = await GetExistingAsync(id, ct);
        measurement.RecordTimestamp(type, value);
        await _repository.SaveChangesAsync(ct);
        return MeasurementDto.FromEntity(measurement);
    }

    public async Task<MeasurementDto> ClearTimestampAsync(int id, TimestampType type, CancellationToken ct = default)
    {
        var measurement = await GetExistingAsync(id, ct);
        measurement.ClearTimestamp(type);
        await _repository.SaveChangesAsync(ct);
        return MeasurementDto.FromEntity(measurement);
    }

    public async Task<MeasurementDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var measurement = await _repository.GetByIdAsync(id, ct);
        return measurement is null ? null : MeasurementDto.FromEntity(measurement);
    }

    public async Task<IReadOnlyList<MeasurementDto>> GetByDmcIdAsync(string dmcId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dmcId)) return [];
        var measurements = await _repository.GetByDmcIdAsync(dmcId.Trim(), ct);
        return measurements.Select(MeasurementDto.FromEntity).ToList();
    }

    public async Task<IReadOnlyList<MeasurementDto>> GetAllAsync(CancellationToken ct = default)
    {
        var measurements = await _repository.GetAllAsync(ct);
        return measurements.Select(MeasurementDto.FromEntity).ToList();
    }

    /// <summary>
    /// Szakaszonkénti statisztika. Minden szakaszt csak azokon a méréseken számolunk, ahol
    /// mindkét határoló időbélyeg ismert – a hiányzó adat nem torzítja az átlagot.
    /// (Prototípusban memóriában számolunk; nagy adatmennyiségnél ezt SQL-be kell vinni.)
    /// </summary>
    public async Task<LeadTimeSummary> GetLeadTimeSummaryAsync(CancellationToken ct = default)
    {
        var measurements = await _repository.GetAllAsync(ct);

        var segments = ProcessSegment.All
            .Select(segment => BuildStatistics(segment, measurements))
            .ToList();

        // Mérési idő aránya: csak ahol T3–T4 és T1–T5 is ismert.
        var pairs = measurements
            .Select(m => m.CalculateDurations())
            .Where(d => d.MeasurementCycle is not null && d.TotalLeadTime > TimeSpan.Zero)
            .ToList();

        double? share = pairs.Count == 0
            ? null
            : pairs.Sum(d => d.MeasurementCycle!.Value.TotalSeconds) / pairs.Sum(d => d.TotalLeadTime!.Value.TotalSeconds);

        return new LeadTimeSummary(
            measurements.Count,
            measurements.Count(m => m.IsComplete),
            segments,
            share);
    }

    // ------------------------------------------------------------------

    /// <summary>
    /// Kérésből domain entitás. Az időbélyegeket időrendben rögzítjük, így a domain
    /// sorrend-ellenőrzése minden egyes értékre lefut.
    /// </summary>
    private Measurement BuildMeasurement(CreateMeasurementRequest request)
    {
        var measurement = new Measurement(request.DmcId, request.MachineId, request.Priority);
        foreach (var (type, value) in request.ProvidedTimestamps())
        {
            EnsureNotInFuture(type, value);
            measurement.RecordTimestamp(type, value);
        }
        return measurement;
    }

    private async Task<Measurement> GetExistingAsync(int id, CancellationToken ct) =>
        await _repository.GetByIdAsync(id, ct)
        ?? throw new NotFoundException($"Nem található mérés ezzel az azonosítóval: {MeasurementDto.FormatUniqueId(id)}");

    /// <summary>
    /// Jövőbeli időpont tipikusan elgépelés (pl. 2062 a 2026 helyett). Ez a szabály az
    /// aktuális időtől függ, ezért nem a domainben, hanem itt van – a TimeProvider
    /// injektálható, így tesztben "megállítható" az óra.
    /// </summary>
    private void EnsureNotInFuture(TimestampType type, DateTime value)
    {
        var now = _timeProvider.GetLocalNow().DateTime;
        if (value > now + FutureTolerance)
            throw new InvalidMeasurementDataException(
                $"T{(int)type} ({type}) nem lehet jövőbeli időpont: {TimestampFormat.Format(value)}.");
    }

    private static SegmentStatistics BuildStatistics(ProcessSegment segment, IEnumerable<Measurement> measurements)
    {
        var values = measurements
            .Select(m => m.GetDuration(segment))
            .OfType<TimeSpan>()   // a null értékeket kiszűri
            .ToList();

        if (values.Count == 0)
            return new SegmentStatistics(segment, 0, null, null, null);

        var average = TimeSpan.FromTicks((long)values.Average(v => v.Ticks));
        return new SegmentStatistics(segment, values.Count, average, values.Min(), values.Max());
    }
}
