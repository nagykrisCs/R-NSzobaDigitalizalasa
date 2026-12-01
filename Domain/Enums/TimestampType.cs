namespace ZeissMeasurementTracking.Domain.Enums;

/// <summary>
/// Az öt időbélyeges modell eseményei. A számérték egyben a kötelező időrendi sorrend is
/// (T1 ≤ T2 ≤ T3 ≤ T4 ≤ T5), ezt használja a validáció.
/// </summary>
public enum TimestampType
{
    /// <summary>T1 – alkatrész regisztrációja.</summary>
    Registered = 1,

    /// <summary>T2 – alkatrész mérőszobába érkezése.</summary>
    Arrived = 2,

    /// <summary>T3 – mérés tényleges kezdete.</summary>
    Started = 3,

    /// <summary>T4 – mérés tényleges befejezése (fizikai mérésvég).</summary>
    Finished = 4,

    /// <summary>T5 – operátori OK / checkout. Pontos jelentése még ellenőrizendő!</summary>
    Confirmed = 5
}
