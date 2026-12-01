using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.UseCases.RoomMap;

/// <summary>
/// Ciklusidő-minták a SAJÁT, már lezárt mérésekből ("elkezdjük gyűjteni az adatokat").
/// Csak megbízható mérések számítanak: van START és ZARAS, nincs ellentmondás vagy bizonytalan dátum,
/// és a ciklus nem hosszabb a maximálisnál.
/// </summary>
public sealed class HistoryCycleTimeSource : ICycleTimeSampleSource
{
    private const MeasurementIssues Unreliable =
        MeasurementIssues.StartMissing | MeasurementIssues.ConflictingEvents | MeasurementIssues.DateUncertain;

    private readonly IMeasurementRepository _measurements;
    private readonly PartKeyResolver _partKeys;
    private readonly EstimationOptions _options;
    private readonly CalypsoIngestionOptions _ingestion;
    private readonly TimeProvider _time;

    public HistoryCycleTimeSource(IMeasurementRepository measurements, PartKeyResolver partKeys,
        EstimationOptions options, CalypsoIngestionOptions ingestion, TimeProvider time)
    {
        _measurements = measurements;
        _partKeys = partKeys;
        _options = options;
        _ingestion = ingestion;
        _time = time;
    }

    public string Name => "Saját előzmények";
    public int Priority => 20;

    public async Task<IReadOnlyList<CycleTimeSample>> GetSamplesAsync(CancellationToken ct = default)
    {
        var since = _time.GetLocalNow().DateTime - _options.HistoryWindow;
        var completed = await _measurements.GetCompletedSinceAsync(since, ct);

        return completed
            .Where(m => (m.Issues & Unreliable) == 0
                        && m.ActualCycleTime is { } c && c > TimeSpan.Zero && c <= _ingestion.MaxCycleDuration)
            .Select(m => new CycleTimeSample(_partKeys.Resolve(m.DmcId), m.MachineId, m.ActualCycleTime!.Value))
            .ToList();
    }
}
