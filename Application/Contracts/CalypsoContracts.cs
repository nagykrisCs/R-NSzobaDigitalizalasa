using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>A TXT-fájl egy érvényes, beolvasott sora (formai ellenőrzés után, üzleti ellenőrzés előtt).</summary>
public sealed record CalypsoEventRecord(
    string DmcId,
    TimeOnly Time,
    string MachineId,
    string RawLine,
    int LineNumber);

/// <summary>
/// Egy feldolgozandó fájltartalom-pillanatkép: melyik fájlból, milyen típusú események, és a dátum
/// meghatározásához szükséges időpontok (a fájl utolsó módosítása és az észlelés ideje, helyi idő).
/// </summary>
public sealed record CalypsoFileSnapshot(
    MeasurementEventType EventType,
    string SourceFile,
    DateTime FileLastWriteTime,
    DateTime DetectedAt,
    IReadOnlyList<CalypsoEventRecord> Records);

/// <summary>Egy sor feldolgozásának eredménye.</summary>
public sealed record EventIngestionOutcome(
    CalypsoEventRecord Record,
    MeasurementEventType EventType,
    DateTime EventTime,
    bool IsDateUncertain,
    EventMatchOutcome Outcome,
    int? MeasurementId,
    TimeSpan? ActualCycleTime,
    string? Note);

public sealed record IngestionResult(IReadOnlyList<EventIngestionOutcome> Outcomes);

/// <summary>Esemény megjelenítéshez / exporthoz.</summary>
public sealed record MeasurementEventDto(
    int Id,
    MeasurementEventType EventType,
    string DmcId,
    string MachineId,
    DateTime EventTime,
    bool IsDateUncertain,
    string SourceFile,
    DateTime ReceivedAt,
    EventMatchOutcome Outcome,
    int? MeasurementId,
    string? Note);
