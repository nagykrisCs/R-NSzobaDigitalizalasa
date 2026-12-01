using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>Egy folyamatszakasz statisztikája az összes olyan mérésre, ahol a szakasz kiszámítható.</summary>
public sealed record SegmentStatistics(
    ProcessSegment Segment,
    int SampleCount,
    TimeSpan? Average,
    TimeSpan? Minimum,
    TimeSpan? Maximum);

/// <summary>
/// Átfutási és veszteségidő-összesítés.
/// MeasurementShareOfLeadTime: a tényleges mérési idő aránya a teljes átfutáshoz képest,
/// csak azokon a méréseken számolva, ahol mindkettő ismert (0–1 közötti érték).
/// </summary>
public sealed record LeadTimeSummary(
    int MeasurementCount,
    int CompleteMeasurementCount,
    IReadOnlyList<SegmentStatistics> Segments,
    double? MeasurementShareOfLeadTime);
