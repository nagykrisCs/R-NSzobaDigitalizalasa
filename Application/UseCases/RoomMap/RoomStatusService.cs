using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Application.UseCases.RoomMap;

public interface IRoomStatusService
{
    Task<RoomSnapshot> GetSnapshotAsync(CancellationToken ct = default);
}

/// <summary>
/// A mérőszoba-térkép adatai: melyik gépen mi mérődik, mióta, és mennyi van hátra.
///
/// Gépenként a legutóbbi aktivitás (START vagy ZARAS) dönt:
///  - ha az egy nyitott mérés (START van, ZARAS nincs) → az az aktuális mérés;
///  - különben a gép szabad, és a legutóbb lezárt mérést mutatjuk.
/// Így ha egy ZARAS elveszett, a következő START "felülírja" a gép állapotát.
///
/// Hátralévő idő = várható ciklusidő − eltelt idő (a becslés forrását is visszaadjuk).
/// </summary>
public sealed class RoomStatusService : IRoomStatusService
{
    private readonly IMeasurementRepository _measurements;
    private readonly IEnumerable<ICycleTimeSampleSource> _sources;
    private readonly PartKeyResolver _partKeys;
    private readonly EstimationOptions _estimation;
    private readonly RoomLayoutOptions _room;
    private readonly CalypsoIngestionOptions _ingestion;
    private readonly TimeProvider _time;

    public RoomStatusService(IMeasurementRepository measurements, IEnumerable<ICycleTimeSampleSource> sources,
        PartKeyResolver partKeys, EstimationOptions estimation, RoomLayoutOptions room,
        CalypsoIngestionOptions ingestion, TimeProvider time)
    {
        _measurements = measurements;
        _sources = sources;
        _partKeys = partKeys;
        _estimation = estimation;
        _room = room;
        _ingestion = ingestion;
        _time = time;
    }

    public async Task<RoomSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        var now = _time.GetLocalNow().DateTime;
        var since = now - (_room.ActivityWindow > _ingestion.MaxCycleDuration ? _room.ActivityWindow : _ingestion.MaxCycleDuration);
        var recent = await _measurements.GetActiveOrRecentAsync(since, ct);
        var estimator = new CycleTimeEstimator(_sources, _estimation);

        var byMachine = recent.GroupBy(m => m.MachineId).ToDictionary(g => g.Key, g => g.ToList());
        var machines = new List<MachineStatusDto>();

        // 1. a konfigurált gépek a megadott helyükön
        foreach (var layout in _room.Machines)
        {
            byMachine.Remove(layout.MachineId, out var list);
            machines.Add(await BuildAsync(layout.MachineId, layout.Name ?? layout.MachineId, layout.Column, layout.Row, true, list ?? [], now, estimator, ct));
        }

        // 2. adatokban megjelenő, de nem konfigurált gépek: a rács végére, hogy ne vesszenek el
        var columns = Math.Max(4, _room.Machines.Select(m => m.Column).DefaultIfEmpty(0).Max());
        var nextSlot = _room.Machines.Select(m => (m.Row - 1) * columns + m.Column).DefaultIfEmpty(0).Max();
        foreach (var (machineId, list) in byMachine.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var row = nextSlot / columns + 1;
            var column = nextSlot % columns + 1;
            nextSlot++;
            machines.Add(await BuildAsync(machineId, machineId, column, row, false, list, now, estimator, ct));
        }

        return new RoomSnapshot(_room.Title, now, machines);
    }

    private async Task<MachineStatusDto> BuildAsync(string machineId, string name, int column, int row, bool configured,
        List<Measurement> measurements, DateTime now, CycleTimeEstimator estimator, CancellationToken ct)
    {
        var latestActivity = measurements
            .OrderByDescending(m => Max(m.StartedAt, m.FinishedAt))
            .ThenByDescending(m => m.Id)
            .FirstOrDefault();

        var lastFinished = measurements
            .Where(m => m.FinishedAt is not null)
            .OrderByDescending(m => m.FinishedAt)
            .FirstOrDefault();

        var last = lastFinished is null ? null : new LastMeasurementDto(
            Contracts.MeasurementDto.FormatUniqueId(lastFinished.Id), lastFinished.DmcId, lastFinished.StartedAt,
            lastFinished.FinishedAt!.Value, lastFinished.ActualCycleTime?.TotalSeconds);

        if (latestActivity is not { IsOpen: true } open)
            return new MachineStatusDto(machineId, name, column, row, configured, MachineState.Idle, null, last);

        var elapsed = now - open.StartedAt!.Value;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;   // pár mp-es óraeltérés

        var partKey = _partKeys.Resolve(open.DmcId);
        var estimate = await estimator.EstimateAsync(partKey, machineId, ct);

        double? remaining = null, progress = null;
        DateTime? expectedFinish = null;
        var state = MachineState.Measuring;

        if (estimate is not null)
        {
            var expected = estimate.Statistics.Expected;
            remaining = (expected - elapsed).TotalSeconds;           // negatív = túllépés
            expectedFinish = open.StartedAt.Value + expected;
            progress = Math.Clamp(elapsed / expected, 0, 1);
            if (elapsed > expected * (1 + _estimation.OverdueTolerance))
                state = MachineState.Overdue;
        }

        if (elapsed > _ingestion.MaxCycleDuration)
            state = MachineState.Unknown;

        var estimateDto = estimate is null ? null : new CycleTimeEstimateDto(
            estimate.Statistics.Expected.TotalSeconds,
            estimate.Statistics.Median.TotalSeconds,
            estimate.Statistics.SampleCount,
            estimate.Statistics.UsedSampleCount,
            estimate.SourceName,
            estimate.Basis == EstimateBasis.PartOnMachine ? "alkatrész + gép" : "alkatrész (minden gép)");

        var current = new CurrentMeasurementDto(open.Id, Contracts.MeasurementDto.FormatUniqueId(open.Id), open.DmcId,
            partKey, open.StartedAt.Value, elapsed.TotalSeconds, estimateDto, remaining, expectedFinish, progress);

        return new MachineStatusDto(machineId, name, column, row, configured, state, current, last);
    }

    private static DateTime Max(DateTime? a, DateTime? b) =>
        (a ?? DateTime.MinValue) > (b ?? DateTime.MinValue) ? a ?? DateTime.MinValue : b ?? DateTime.MinValue;
}
