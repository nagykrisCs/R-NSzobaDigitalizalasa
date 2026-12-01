using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Domain.Services;

namespace ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;

/// <summary>
/// A START/ZARAS események feldolgozásának használati esete.
///
/// Soronként:
///  1. dátum kikövetkeztetése (EventDateResolver),
///  2. duplikációszűrés (adatbázisban már meglévő esemény / ismételten kiírt fájltartalom),
///  3. párosítás (MeasurementEventMatcher – domain szabály),
///  4. mentés: az esemény ÉS a mérés változása egy tranzakcióban (IUnitOfWork).
///
/// Soronként mentünk, hogy egy többsoros fájl későbbi sorai lássák a korábbi sorok eredményét.
/// Ha a mentés félúton elhasal, az újrapróbálás a már elmentett sorokat duplikátumként átugorja.
/// </summary>
public sealed class CalypsoEventIngestionService : ICalypsoEventIngestionService
{
    private readonly IMeasurementRepository _measurements;
    private readonly IMeasurementEventRepository _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly CalypsoIngestionOptions _options;
    private readonly EventDateResolver _dateResolver;
    private readonly MeasurementEventMatcher _matcher;
    private readonly TimeProvider _timeProvider;

    public CalypsoEventIngestionService(
        IMeasurementRepository measurements,
        IMeasurementEventRepository events,
        IUnitOfWork unitOfWork,
        CalypsoIngestionOptions options,
        TimeProvider timeProvider)
    {
        _measurements = measurements;
        _events = events;
        _unitOfWork = unitOfWork;
        _options = options;
        _timeProvider = timeProvider;
        _dateResolver = new EventDateResolver(options.DateResolution);
        _matcher = new MeasurementEventMatcher(options.MaxCycleDuration);
    }

    public async Task<IngestionResult> IngestAsync(CalypsoFileSnapshot snapshot, CancellationToken ct = default)
    {
        var outcomes = new List<EventIngestionOutcome>(snapshot.Records.Count);
        foreach (var record in snapshot.Records)
        {
            ct.ThrowIfCancellationRequested();
            outcomes.Add(await IngestRecordAsync(snapshot, record, ct));
        }
        return new IngestionResult(outcomes);
    }

    public async Task<IReadOnlyList<MeasurementEventDto>> GetRecentEventsAsync(int count, CancellationToken ct = default)
    {
        var events = await _events.GetRecentAsync(count, ct);
        return events.Select(e => new MeasurementEventDto(
            e.Id, e.EventType, e.DmcId, e.MachineId, e.EventTime, e.IsDateUncertain,
            e.SourceFile, e.ReceivedAt, e.Outcome, e.MeasurementId, e.Note)).ToList();
    }

    private async Task<EventIngestionOutcome> IngestRecordAsync(CalypsoFileSnapshot snapshot, CalypsoEventRecord record, CancellationToken ct)
    {
        var resolved = _dateResolver.Resolve(record.Time, snapshot.FileLastWriteTime, snapshot.DetectedAt);
        var dmc = record.DmcId.Trim();
        var machine = record.MachineId.Trim();

        EventIngestionOutcome Result(EventMatchOutcome outcome, Measurement? m, string? note) => new(
            record, snapshot.EventType, resolved.EventTime, resolved.IsUncertain, outcome,
            m is { IsTransient: false } ? m.Id : null, m?.ActualCycleTime, note);

        // --- 1. duplikáció: pontosan ez az esemény már el van mentve (pl. újraindítás után) ---
        if (await _events.ExistsAsync(snapshot.EventType, dmc, machine, resolved.EventTime, ct))
            return Result(EventMatchOutcome.Duplicate, null, "Az esemény már rögzítve van.");

        // --- 2. duplikáció: a CALYPSO ugyanazt a sort írta ki újra (a fájl "megérintve", de tartalma azonos).
        //        Ilyenkor a fájl új módosítási ideje miatt a kikövetkeztetett dátum elcsúszhatna egy nappal.
        var latest = await _events.GetLatestFromSourceAsync(snapshot.SourceFile, ct);
        if (latest is not null && latest.RawLine == record.RawLine && latest.EventType == snapshot.EventType)
            return Result(EventMatchOutcome.Duplicate, latest.Measurement,
                "A forrásfájl ugyanazt a sort tartalmazza, mint a legutóbb feldolgozott esemény.");

        // --- 3. esemény létrehozása + párosítás ---
        MeasurementEvent evt;
        try
        {
            evt = new MeasurementEvent(snapshot.EventType, dmc, machine, record.Time, resolved.EventTime,
                resolved.ReferenceTime, resolved.IsUncertain, snapshot.SourceFile, record.RawLine,
                _timeProvider.GetLocalNow().DateTime);
        }
        catch (DomainException ex)
        {
            // Az alapadatok érvénytelenek (pl. túl hosszú DMC): nem tárolható eseményként.
            return Result(EventMatchOutcome.Rejected, null, ex.Message);
        }

        var window = _options.MaxCycleDuration;
        var candidates = await _measurements.GetForMatchingAsync(dmc, machine,
            resolved.EventTime - window, resolved.EventTime + window, ct);

        MatchResult match;
        try
        {
            match = _matcher.Match(evt, candidates);
        }
        catch (DomainException ex)
        {
            // Ellentmond a meglévő adatoknak (pl. negatív ciklusidő keletkezne): eltároljuk elutasítottként,
            // hogy látható legyen, de mérést nem módosít.
            evt.RecordOutcome(EventMatchOutcome.Rejected, null, ex.Message);
            await _events.AddAsync(evt, ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return Result(EventMatchOutcome.Rejected, null, ex.Message);
        }

        if (match.Outcome == EventMatchOutcome.Duplicate)
            return Result(EventMatchOutcome.Duplicate, match.Measurement, match.Note);

        if (match.IsNewMeasurement && match.Measurement is not null)
            await _measurements.AddAsync(match.Measurement, ct);

        // --- 4. ugyanazon a gépen nyitva maradt korábbi mérések jelölése (valószínűleg elveszett ZARAS) ---
        if (snapshot.EventType == MeasurementEventType.Start && _options.FlagOpenMeasurementsOnNewStart)
        {
            var stillOpen = await _measurements.GetUnflaggedOpenOnMachineAsync(machine, resolved.EventTime, ct);
            foreach (var open in stillOpen.Where(m => !ReferenceEquals(m, match.Measurement)))
                open.FlagIssue(MeasurementIssues.EndMissing);
        }

        evt.RecordOutcome(match.Outcome, match.Measurement, match.Note);
        await _events.AddAsync(evt, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return Result(match.Outcome, match.Measurement, match.Note);
    }
}
