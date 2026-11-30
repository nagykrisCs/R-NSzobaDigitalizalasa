using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Persistence;

/// <summary>
/// A JSON-fájl tartalma. Szándékosan egyszerű "rekord" típusok (nem a domain entitások),
/// mert a domain entitások privát setterei nem szerializálhatók közvetlenül – és így a fájlformátum
/// akkor sem változik, ha a domain osztályok belseje átalakul.
/// </summary>
internal sealed record JsonStoreDocument(
    int SchemaVersion,
    long Revision,
    List<MeasurementRecord> Measurements,
    List<MeasurementEventRecord> Events)
{
    public const int CurrentSchemaVersion = 1;
    public static JsonStoreDocument Empty() => new(CurrentSchemaVersion, 0, [], []);
}

internal sealed record MeasurementRecord(
    int Id,
    string DmcId,
    string MachineId,
    int? Priority,
    DateTime? RegisteredAt,
    DateTime? ArrivedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    DateTime? ConfirmedAt,
    MeasurementIssues Issues);

internal sealed record MeasurementEventRecord(
    int Id,
    MeasurementEventType EventType,
    string DmcId,
    string MachineId,
    TimeOnly RawTime,
    DateTime EventTime,
    DateTime ReferenceTime,
    bool IsDateUncertain,
    string SourceFile,
    string RawLine,
    DateTime ReceivedAt,
    int? MeasurementId,
    EventMatchOutcome Outcome,
    string? Note);
