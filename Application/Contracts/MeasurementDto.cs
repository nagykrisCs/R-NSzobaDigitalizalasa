using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>
/// A mérés "kifelé mutatott", csak olvasható nézete. A felület ezt kapja, nem magát az entitást,
/// így a felület véletlenül sem tudja megkerülni a domain szabályait.
/// </summary>
public sealed record MeasurementDto(
    int Id,
    string UniqueId,
    string DmcId,
    string MachineId,
    int? Priority,
    DateTime? RegisteredAt,
    DateTime? ArrivedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    DateTime? ConfirmedAt,
    MeasurementStatus Status,
    ProcessDurations Durations,
    IReadOnlyList<TimestampType> MissingTimestamps,
    MeasurementIssues Issues)
{
    /// <summary>Az emberi olvasásra szánt egyedi azonosító formátuma (pl. UID-0001).</summary>
    public static string FormatUniqueId(int id) => $"{Common.AppConstants.UniqueIdPrefix}{id:D4}";

    public static MeasurementDto FromEntity(Measurement m) => new(
        m.Id,
        FormatUniqueId(m.Id),
        m.DmcId,
        m.MachineId,
        m.Priority,
        m.RegisteredAt,
        m.ArrivedAt,
        m.StartedAt,
        m.FinishedAt,
        m.ConfirmedAt,
        m.Status,
        m.CalculateDurations(),
        m.GetMissingTimestamps(),
        m.Issues);
}
