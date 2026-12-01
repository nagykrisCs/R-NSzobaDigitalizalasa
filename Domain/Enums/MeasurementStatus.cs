namespace ZeissMeasurementTracking.Domain.Enums;

/// <summary>
/// A mérés állapota. NEM tároljuk külön mezőben, hanem az időbélyegekből számítjuk,
/// így soha nem kerülhet ellentmondásba velük.
/// </summary>
public enum MeasurementStatus
{
    /// <summary>Létrehozva, még nincs egyetlen időbélyeg sem.</summary>
    Created = 0,
    Registered = 1,
    Arrived = 2,
    InProgress = 3,
    Finished = 4,
    Confirmed = 5
}
