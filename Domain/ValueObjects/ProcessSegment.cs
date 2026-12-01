using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Domain.ValueObjects;

/// <summary>
/// Egy folyamatszakasz definíciója: két időbélyeg közötti időtartam (pl. T3–T4 = mérési ciklusidő).
///
/// Értékobjektum (value object): nincs saját azonosítója, csak az értékei számítanak,
/// és változtathatatlan (immutable). A C# <c>record</c> pont erre való: az egyenlőséget
/// automatikusan érték szerint vizsgálja.
/// </summary>
public sealed record ProcessSegment(string Code, string Name, TimestampType From, TimestampType To)
{
    public static readonly ProcessSegment RegistrationToArrival =
        new("T1–T2", "Regisztráció → mérőszobába érkezés", TimestampType.Registered, TimestampType.Arrived);

    public static readonly ProcessSegment WaitingAndPreparation =
        new("T2–T3", "Mérőszobai várakozás és előkészítés", TimestampType.Arrived, TimestampType.Started);

    public static readonly ProcessSegment MeasurementCycle =
        new("T3–T4", "Tényleges mérési ciklusidő", TimestampType.Started, TimestampType.Finished);

    public static readonly ProcessSegment PostMeasurementDelay =
        new("T4–T5", "Mérés utáni operátori késleltetés", TimestampType.Finished, TimestampType.Confirmed);

    public static readonly ProcessSegment TotalLeadTime =
        new("T1–T5", "Teljes nyilvántartott átfutási idő", TimestampType.Registered, TimestampType.Confirmed);

    /// <summary>Az egymást követő részszakaszok (ezek összege adja a teljes átfutást).</summary>
    public static IReadOnlyList<ProcessSegment> Steps { get; } =
        [RegistrationToArrival, WaitingAndPreparation, MeasurementCycle, PostMeasurementDelay];

    /// <summary>Minden szakasz, a teljes átfutással együtt.</summary>
    public static IReadOnlyList<ProcessSegment> All { get; } = [.. Steps, TotalLeadTime];
}
