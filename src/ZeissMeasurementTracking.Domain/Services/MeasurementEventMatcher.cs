using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Domain.Services;

/// <summary>A párosítás eredménye: mi történt, melyik méréssel, és új-e a mérés.</summary>
public sealed record MatchResult(
    EventMatchOutcome Outcome,
    Measurement? Measurement,
    bool IsNewMeasurement,
    string? Note = null);

/// <summary>
/// START és END (ZARAS) események párosítása mérési ciklusokká.
///
/// Domain service: tiszta üzleti logika, nincs adatbázis- vagy fájlfüggősége, ezért könnyen
/// tesztelhető. A hívó (Application réteg) adja át a szóba jöhető méréseket ("jelöltek").
///
/// Szabályok (mindig azonos DMC + azonos gépszám, időrend szerint):
///  START t időpontban
///   1. Ha már van mérés pontosan ezzel a StartedAt-tel → duplikátum.
///   2. Ha van pár nélküli END (StartedAt üres) t után, MaxCycleDuration-ön belül, és közben nem
///      indult másik ciklus → a START ehhez tartozik (az END korábban érkezett: sorrenden kívüli).
///   3. Egyébként új mérési ciklus (új MeasurementId).
///  END t időpontban
///   1. A legutóbbi START, amely t előtt (vagy t-ben) indult, MaxCycleDuration-ön belül:
///      - ha nyitott → lezárjuk (ActualCycleTime = t − StartedAt);
///      - ha már pontosan ezzel az END-del zárult → duplikátum;
///      - ha más END-del zárult → ellentmondás: pár nélküli END lesz, mindkettő jelölve.
///   2. Ha nincs ilyen START → pár nélküli END (StartMissing jelzéssel).
///
/// Negatív ciklusidő így nem keletkezhet: END csak nála nem későbbi STARThoz párosulhat.
/// </summary>
public sealed class MeasurementEventMatcher
{
    private readonly TimeSpan _maxCycleDuration;

    public MeasurementEventMatcher(TimeSpan maxCycleDuration)
    {
        if (maxCycleDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxCycleDuration), "A maximális ciklusidőnek pozitívnak kell lennie.");
        _maxCycleDuration = maxCycleDuration;
    }

    public MatchResult Match(MeasurementEvent evt, IEnumerable<Measurement> candidates)
    {
        // Csak az azonos DMC + gép páros jöhet szóba (a hívó szűrhet tágabban is).
        var sameCycleKey = candidates
            .Where(m => m.DmcId == evt.DmcId && m.MachineId == evt.MachineId)
            .ToList();

        var result = evt.EventType == MeasurementEventType.Start
            ? MatchStart(evt, sameCycleKey)
            : MatchEnd(evt, sameCycleKey);

        if (evt.IsDateUncertain && result.Measurement is not null && result.Outcome != EventMatchOutcome.Duplicate)
            result.Measurement.FlagIssue(MeasurementIssues.DateUncertain);

        return result;
    }

    private MatchResult MatchStart(MeasurementEvent evt, List<Measurement> candidates)
    {
        var t = evt.EventTime;

        var duplicate = candidates.FirstOrDefault(m => m.StartedAt == t);
        if (duplicate is not null)
            return new MatchResult(EventMatchOutcome.Duplicate, duplicate, false, "Ez a START már rögzítve van.");

        // Sorrenden kívüli érkezés: az END már megvan, a START most jön.
        var orphanEnd = candidates
            .Where(m => m.StartedAt is null
                        && m.FinishedAt is { } f && f >= t && f - t <= _maxCycleDuration)
            .OrderBy(m => m.FinishedAt)
            .FirstOrDefault();

        if (orphanEnd is not null)
        {
            // Ha t és az END között már indult egy másik ciklus, akkor az END nem ehhez a STARThoz tartozik.
            var anotherStartInBetween = candidates.Any(m =>
                m.StartedAt is { } s && s > t && s <= orphanEnd.FinishedAt);

            if (!anotherStartInBetween)
            {
                orphanEnd.RecordTimestamp(TimestampType.Started, t);
                orphanEnd.ResolveIssue(MeasurementIssues.StartMissing);
                return new MatchResult(EventMatchOutcome.StartMatchedToEarlierEnd, orphanEnd, false,
                    "A START a hozzá tartozó END után érkezett (sorrenden kívüli feldolgozás).");
            }
        }

        var measurement = new Measurement(evt.DmcId, evt.MachineId);
        measurement.RecordTimestamp(TimestampType.Started, t);
        return new MatchResult(EventMatchOutcome.NewMeasurementStarted, measurement, true);
    }

    private MatchResult MatchEnd(MeasurementEvent evt, List<Measurement> candidates)
    {
        var t = evt.EventTime;

        var duplicateOrphan = candidates.FirstOrDefault(m => m.StartedAt is null && m.FinishedAt == t);
        if (duplicateOrphan is not null)
            return new MatchResult(EventMatchOutcome.Duplicate, duplicateOrphan, false, "Ez az END már rögzítve van.");

        var latestStart = candidates
            .Where(m => m.StartedAt is { } s && s <= t && t - s <= _maxCycleDuration)
            .OrderByDescending(m => m.StartedAt)
            .FirstOrDefault();

        string? note = null;
        if (latestStart is not null)
        {
            if (latestStart.FinishedAt is null)
            {
                latestStart.RecordTimestamp(TimestampType.Finished, t);
                latestStart.ResolveIssue(MeasurementIssues.EndMissing);
                return new MatchResult(EventMatchOutcome.EndMatchedToStart, latestStart, false);
            }

            if (latestStart.FinishedAt == t)
                return new MatchResult(EventMatchOutcome.Duplicate, latestStart, false, "Ez az END már rögzítve van.");

            // A legutóbbi START-nak már van másik END-je: ellentmondás, mindkét rekordot megjelöljük.
            latestStart.FlagIssue(MeasurementIssues.ConflictingEvents);
            note = $"A legutóbbi START ({latestStart.StartedAt:yyyy.MM.dd HH:mm:ss}) már le van zárva " +
                   $"({latestStart.FinishedAt:yyyy.MM.dd HH:mm:ss}); ez az END külön, pár nélküli rekord lett.";
        }

        var orphan = new Measurement(evt.DmcId, evt.MachineId);
        orphan.RecordTimestamp(TimestampType.Finished, t);
        orphan.FlagIssue(MeasurementIssues.StartMissing);
        if (note is not null) orphan.FlagIssue(MeasurementIssues.ConflictingEvents);

        return new MatchResult(EventMatchOutcome.OrphanEndRecorded, orphan, true,
            note ?? "Nincs hozzá tartozó START (MaxCycleDuration-ön belül).");
    }
}
