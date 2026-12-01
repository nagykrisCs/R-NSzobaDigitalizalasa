using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.Persistence;

/// <summary>
/// Egy feldolgozási munkamenet a JSON-tárolón. Ugyanazokat az Application-interfészeket valósítja meg,
/// mint az EF Core-os változat – ezért a CalypsoEventIngestionService változtatás nélkül működik vele
/// (az onion architektúra előnye: a mag nem tudja, milyen tárolóval dolgozik).
///
/// Megnyitáskor a mentett rekordokból domain entitásokat épít ("rehidratálás"); a változások csak
/// SaveChangesAsync-kor kerülnek a fájlba. Hiba esetén a munkamenetet egyszerűen eldobjuk – a fájl
/// és a memóriabeli állapot érintetlen marad.
/// </summary>
public sealed class JsonStoreSession : IMeasurementRepository, IMeasurementEventRepository, IUnitOfWork
{
    private readonly JsonFileDatabase _database;
    /// <summary>Az a mentett változat, amelyre ez a munkamenet épül (minden saját mentés után nő).</summary>
    private long _baseRevision;
    private readonly List<Measurement> _measurements;
    private readonly List<MeasurementEvent> _events;

    internal JsonStoreSession(JsonFileDatabase database, JsonStoreDocument document)
    {
        _database = database;
        _baseRevision = document.Revision;
        _measurements = document.Measurements.Select(ToEntity).ToList();
        var byId = _measurements.ToDictionary(m => m.Id);
        _events = document.Events.Select(r => ToEntity(r, byId)).ToList();
    }

    // ---------------- IMeasurementRepository ----------------

    public Task AddAsync(Measurement measurement, CancellationToken ct = default)
    {
        _measurements.Add(measurement);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<Measurement> measurements, CancellationToken ct = default)
    {
        _measurements.AddRange(measurements);
        return Task.CompletedTask;
    }

    public Task<Measurement?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(_measurements.FirstOrDefault(m => m.Id == id && !m.IsTransient));

    public Task<IReadOnlyList<Measurement>> GetByDmcIdAsync(string dmcId, CancellationToken ct = default) =>
        Result(_measurements.Where(m => m.DmcId == dmcId).OrderBy(m => m.Id));

    public Task<IReadOnlyList<Measurement>> GetAllAsync(CancellationToken ct = default) =>
        Result(_measurements.OrderBy(m => m.Id));

    public Task<IReadOnlyList<Measurement>> GetForMatchingAsync(string dmcId, string machineId, DateTime from, DateTime to, CancellationToken ct = default) =>
        Result(_measurements.Where(m => m.DmcId == dmcId && m.MachineId == machineId
                                        && ((m.StartedAt >= from && m.StartedAt <= to) || (m.FinishedAt >= from && m.FinishedAt <= to))));

    public Task<IReadOnlyList<Measurement>> GetCompletedSinceAsync(DateTime since, CancellationToken ct = default) =>
        Result(_measurements.Where(m => m.StartedAt is not null && m.FinishedAt >= since));

    public Task<IReadOnlyList<Measurement>> GetActiveOrRecentAsync(DateTime since, CancellationToken ct = default) =>
        Result(_measurements.Where(m => m.StartedAt >= since || m.FinishedAt >= since));

    public Task<IReadOnlyList<Measurement>> GetUnflaggedOpenOnMachineAsync(string machineId, DateTime startedBefore, CancellationToken ct = default) =>
        Result(_measurements.Where(m => m.MachineId == machineId && m.IsOpen && m.StartedAt < startedBefore
                                        && !m.HasIssue(MeasurementIssues.EndMissing)));

    // ---------------- IMeasurementEventRepository ----------------

    public Task AddAsync(MeasurementEvent measurementEvent, CancellationToken ct = default)
    {
        _events.Add(measurementEvent);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(MeasurementEventType type, string dmcId, string machineId, DateTime eventTime, CancellationToken ct = default) =>
        Task.FromResult(_events.Any(e => e.EventType == type && e.DmcId == dmcId && e.MachineId == machineId && e.EventTime == eventTime));

    public Task<MeasurementEvent?> GetLatestFromSourceAsync(string sourceFile, CancellationToken ct = default) =>
        Task.FromResult(_events.LastOrDefault(e => e.SourceFile == sourceFile));

    public Task<IReadOnlyList<MeasurementEvent>> GetRecentAsync(int count, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MeasurementEvent>>(Enumerable.Reverse(_events).Take(count).ToList());

    // ---------------- IUnitOfWork / IMeasurementRepository.SaveChanges ----------------

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        // Azonosítók kiosztása az új rekordoknak (az adatbázis IDENTITY oszlopának megfelelője).
        var nextMeasurementId = _measurements.Where(m => !m.IsTransient).Select(m => m.Id).DefaultIfEmpty().Max() + 1;
        foreach (var m in _measurements.Where(m => m.IsTransient))
            m.AssignId(nextMeasurementId++);

        var nextEventId = _events.Where(e => !e.IsTransient).Select(e => e.Id).DefaultIfEmpty().Max() + 1;
        foreach (var e in _events.Where(e => e.IsTransient))
            e.AssignId(nextEventId++);

        var document = new JsonStoreDocument(
            JsonStoreDocument.CurrentSchemaVersion,
            _baseRevision,
            _measurements.Select(ToRecord).ToList(),
            _events.Select(ToRecord).ToList());

        _baseRevision = _database.Commit(document, _baseRevision);   // a következő mentés erre épül
        return Task.CompletedTask;
    }

    // ---------------- leképezések ----------------

    private static Task<IReadOnlyList<T>> Result<T>(IEnumerable<T> items) =>
        Task.FromResult<IReadOnlyList<T>>(items.ToList());

    private static Measurement ToEntity(MeasurementRecord r)
    {
        var m = new Measurement(r.DmcId, r.MachineId, r.Priority);
        m.AssignId(r.Id);
        // Időrendben visszajátszva a domain validáció is lefut.
        if (r.RegisteredAt is { } t1) m.RecordTimestamp(TimestampType.Registered, t1);
        if (r.ArrivedAt is { } t2) m.RecordTimestamp(TimestampType.Arrived, t2);
        if (r.StartedAt is { } t3) m.RecordTimestamp(TimestampType.Started, t3);
        if (r.FinishedAt is { } t4) m.RecordTimestamp(TimestampType.Finished, t4);
        if (r.ConfirmedAt is { } t5) m.RecordTimestamp(TimestampType.Confirmed, t5);
        m.FlagIssue(r.Issues);
        return m;
    }

    private static MeasurementEvent ToEntity(MeasurementEventRecord r, IReadOnlyDictionary<int, Measurement> measurements)
    {
        var e = new MeasurementEvent(r.EventType, r.DmcId, r.MachineId, r.RawTime, r.EventTime, r.ReferenceTime,
            r.IsDateUncertain, r.SourceFile, r.RawLine, r.ReceivedAt);
        e.AssignId(r.Id);
        e.RecordOutcome(r.Outcome, r.MeasurementId is { } id ? measurements.GetValueOrDefault(id) : null, r.Note);
        return e;
    }

    private static MeasurementRecord ToRecord(Measurement m) => new(
        m.Id, m.DmcId, m.MachineId, m.Priority, m.RegisteredAt, m.ArrivedAt, m.StartedAt, m.FinishedAt, m.ConfirmedAt, m.Issues);

    private static MeasurementEventRecord ToRecord(MeasurementEvent e) => new(
        e.Id, e.EventType, e.DmcId, e.MachineId, e.RawTime, e.EventTime, e.ReferenceTime, e.IsDateUncertain,
        e.SourceFile, e.RawLine, e.ReceivedAt, e.Measurement?.Id ?? e.MeasurementId, e.Outcome, e.Note);
}
