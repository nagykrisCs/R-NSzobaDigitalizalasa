namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>Egy gép állapota a térképen.</summary>
public enum MachineState
{
    /// <summary>Nincs folyamatban mérés.</summary>
    Idle = 0,

    /// <summary>Mérés folyamatban, a várható időn belül (vagy nincs becslés).</summary>
    Measuring = 1,

    /// <summary>Mérés folyamatban, de túllépte a várható időt (+ tűréshatár).</summary>
    Overdue = 2,

    /// <summary>
    /// Nyitott mérés, de régebbi a maximális ciklusidőnél – valószínűleg elveszett a ZARAS.
    /// A gép tényleges állapota ismeretlen.
    /// </summary>
    Unknown = 3
}

/// <summary>A teljes mérőszoba egy pillanatképe (ezt kapja a webes felület).</summary>
public sealed record RoomSnapshot(string Title, DateTime GeneratedAt, IReadOnlyList<MachineStatusDto> Machines);

public sealed record MachineStatusDto(
    string MachineId,
    string Name,
    int Column,
    int Row,
    bool IsConfigured,
    MachineState State,
    CurrentMeasurementDto? Current,
    LastMeasurementDto? Last);

/// <summary>A gépen éppen futó mérés. Az időtartamok másodpercben (a JavaScript így egyszerűbben kezeli).</summary>
public sealed record CurrentMeasurementDto(
    int MeasurementId,
    string UniqueId,
    string DmcId,
    string PartKey,
    DateTime StartedAt,
    double ElapsedSeconds,
    CycleTimeEstimateDto? Estimate,
    double? RemainingSeconds,
    DateTime? ExpectedFinishAt,
    double? Progress);

public sealed record CycleTimeEstimateDto(
    double ExpectedSeconds,
    double MedianSeconds,
    int SampleCount,
    int UsedSampleCount,
    string SourceName,
    string Basis);

public sealed record LastMeasurementDto(
    string UniqueId,
    string DmcId,
    DateTime? StartedAt,
    DateTime FinishedAt,
    double? CycleSeconds);
