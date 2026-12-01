using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>
/// Új mérés létrehozásához szükséges bemeneti adatok (DTO – Data Transfer Object).
/// A felhasználói felület és az importerek ezt adják át a szolgáltatásnak, így nem kell
/// közvetlenül a domain entitást összerakniuk.
/// </summary>
public sealed record CreateMeasurementRequest(
    string DmcId,
    string MachineId,
    int? Priority,
    DateTime? RegisteredAt = null,
    DateTime? ArrivedAt = null,
    DateTime? StartedAt = null,
    DateTime? FinishedAt = null,
    DateTime? ConfirmedAt = null)
{
    /// <summary>A megadott (nem null) időbélyegek, típusukkal együtt, időrendi sorrendben.</summary>
    public IEnumerable<(TimestampType Type, DateTime Value)> ProvidedTimestamps()
    {
        if (RegisteredAt is { } t1) yield return (TimestampType.Registered, t1);
        if (ArrivedAt is { } t2) yield return (TimestampType.Arrived, t2);
        if (StartedAt is { } t3) yield return (TimestampType.Started, t3);
        if (FinishedAt is { } t4) yield return (TimestampType.Finished, t4);
        if (ConfirmedAt is { } t5) yield return (TimestampType.Confirmed, t5);
    }
}
