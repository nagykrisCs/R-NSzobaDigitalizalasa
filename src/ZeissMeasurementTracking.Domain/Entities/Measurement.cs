using ZeissMeasurementTracking.Domain.Common;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Domain.Entities;

/// <summary>
/// Egy alkatrész egy mérési ciklusa az öt időbélyeggel.
///
/// Ez egy "gazdag" (rich) domain modell: az adat ÉS a hozzá tartozó szabályok egy helyen vannak.
///
/// OOP – EGYSÉGBEZÁRÁS: minden setter private. Az állapot kizárólag a nyilvános metódusokon
/// (RecordTimestamp, ChangePriority, ...) keresztül változhat, és ezek mindig validálnak.
/// Így nem létezhet olyan Measurement objektum, amelyben pl. a T4 korábbi, mint a T3.
///
/// OOP – ÖRÖKLŐDÉS: az Id-t és az egyenlőségvizsgálatot az <see cref="Entity"/> ősosztálytól örökli.
/// </summary>
public class Measurement : Entity
{
    public const int MinPriority = 1;
    public const int MaxPriority = 3;
    public const int DmcIdMaxLength = 100;
    public const int MachineIdMaxLength = 50;

    /// <summary>Alkatrészazonosító. Egy DMC-hez több mérés is tartozhat, ezért NEM kulcs.</summary>
    public string DmcId { get; private set; } = string.Empty;

    /// <summary>Mérőgép azonosítója. Szövegként tároljuk (vezető nullák, betűk is előfordulhatnak).</summary>
    public string MachineId { get; private set; } = string.Empty;

    /// <summary>Prioritás (1–3).</summary>
    public int Priority { get; private set; }

    public DateTime? RegisteredAt { get; private set; }   // T1
    public DateTime? ArrivedAt { get; private set; }      // T2
    public DateTime? StartedAt { get; private set; }      // T3
    public DateTime? FinishedAt { get; private set; }     // T4
    public DateTime? ConfirmedAt { get; private set; }    // T5

    /// <summary>
    /// Paraméter nélküli konstruktor KIZÁRÓLAG az EF Core számára (adatbázisból való betöltéshez).
    /// Private, így a kódból nem lehet "üres", érvénytelen mérést létrehozni.
    /// </summary>
    private Measurement() { }

    /// <summary>Új mérés létrehozása. A konstruktor garantálja, hogy az alapadatok érvényesek.</summary>
    public Measurement(string dmcId, string machineId, int priority)
    {
        DmcId = ValidateIdentifier(dmcId, "DMC-azonosító", DmcIdMaxLength);
        MachineId = ValidateIdentifier(machineId, "Gépazonosító", MachineIdMaxLength);
        Priority = ValidatePriority(priority);
    }

    // ------------------------------------------------------------------
    // Számított tulajdonságok (nincsenek az adatbázisban)
    // ------------------------------------------------------------------

    /// <summary>Az állapot a legkésőbbi rögzített időbélyegből adódik.</summary>
    public MeasurementStatus Status
    {
        get
        {
            // Visszafelé haladva az első kitöltött időbélyeg határozza meg az állapotot.
            foreach (var type in Enum.GetValues<TimestampType>().Reverse())
            {
                if (GetTimestamp(type).HasValue)
                    return (MeasurementStatus)(int)type;
            }
            return MeasurementStatus.Created;
        }
    }

    /// <summary>Igaz, ha mind az öt időbélyeg ki van töltve.</summary>
    public bool IsComplete => GetMissingTimestamps().Count == 0;

    // ------------------------------------------------------------------
    // Állapotváltoztató műveletek (mindegyik validál)
    // ------------------------------------------------------------------

    /// <summary>
    /// Egy időbélyeg rögzítése vagy felülírása. Hiányzó (köztes) időbélyeg megengedett,
    /// de a kitöltött értékeknek mindig időrendben kell lenniük.
    /// </summary>
    /// <exception cref="InvalidTimestampOrderException">Ha a sorrend sérülne.</exception>
    public void RecordTimestamp(TimestampType type, DateTime value)
    {
        EnsureChronologicalOrder(type, value);
        SetTimestamp(type, value);
    }

    /// <summary>Egy időbélyeg törlése (pl. hibás rögzítés javítása). Törlés sosem sérti a sorrendet.</summary>
    public void ClearTimestamp(TimestampType type) => SetTimestamp(type, null);

    public void ChangePriority(int priority) => Priority = ValidatePriority(priority);

    public void AssignMachine(string machineId) =>
        MachineId = ValidateIdentifier(machineId, "Gépazonosító", MachineIdMaxLength);

    // ------------------------------------------------------------------
    // Lekérdező műveletek
    // ------------------------------------------------------------------

    /// <summary>Egy időbélyeg lekérdezése típus alapján.</summary>
    public DateTime? GetTimestamp(TimestampType type) => type switch
    {
        TimestampType.Registered => RegisteredAt,
        TimestampType.Arrived => ArrivedAt,
        TimestampType.Started => StartedAt,
        TimestampType.Finished => FinishedAt,
        TimestampType.Confirmed => ConfirmedAt,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Ismeretlen időbélyeg-típus.")
    };

    /// <summary>A még hiányzó időbélyegek listája.</summary>
    public IReadOnlyList<TimestampType> GetMissingTimestamps() =>
        Enum.GetValues<TimestampType>().Where(t => GetTimestamp(t) is null).ToList();

    /// <summary>Egy szakasz időtartama, vagy null, ha valamelyik határoló időbélyeg hiányzik.</summary>
    public TimeSpan? GetDuration(ProcessSegment segment) =>
        GetTimestamp(segment.To) - GetTimestamp(segment.From);

    /// <summary>Az összes folyamatszakasz időtartama egyben.</summary>
    public ProcessDurations CalculateDurations() => new(
        RegistrationToArrival: GetDuration(ProcessSegment.RegistrationToArrival),
        WaitingAndPreparation: GetDuration(ProcessSegment.WaitingAndPreparation),
        MeasurementCycle: GetDuration(ProcessSegment.MeasurementCycle),
        PostMeasurementDelay: GetDuration(ProcessSegment.PostMeasurementDelay),
        TotalLeadTime: GetDuration(ProcessSegment.TotalLeadTime));

    // ------------------------------------------------------------------
    // Privát segédmetódusok – a külvilág számára láthatatlan belső működés
    // ------------------------------------------------------------------

    private void SetTimestamp(TimestampType type, DateTime? value)
    {
        switch (type)
        {
            case TimestampType.Registered: RegisteredAt = value; break;
            case TimestampType.Arrived: ArrivedAt = value; break;
            case TimestampType.Started: StartedAt = value; break;
            case TimestampType.Finished: FinishedAt = value; break;
            case TimestampType.Confirmed: ConfirmedAt = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(type), type, "Ismeretlen időbélyeg-típus.");
        }
    }

    /// <summary>
    /// Ellenőrzi, hogy az új érték nem korábbi egyetlen korábbi eseménynél sem, és nem
    /// későbbi egyetlen későbbi eseménynél sem. A hiányzó időbélyegeket "átugorja", így
    /// pl. T4 hiányában is ellenőrzi, hogy T5 ≥ T3. Egyenlő időpontok megengedettek.
    /// </summary>
    private void EnsureChronologicalOrder(TimestampType type, DateTime value)
    {
        foreach (var other in Enum.GetValues<TimestampType>())
        {
            if (other == type || GetTimestamp(other) is not DateTime otherValue) continue;

            if (other < type && value < otherValue)
                throw new InvalidTimestampOrderException(
                    $"{Label(type)} ({value:yyyy.MM.dd HH:mm:ss}) nem lehet korábbi, mint {Label(other)} ({otherValue:yyyy.MM.dd HH:mm:ss}).");

            if (other > type && value > otherValue)
                throw new InvalidTimestampOrderException(
                    $"{Label(type)} ({value:yyyy.MM.dd HH:mm:ss}) nem lehet későbbi, mint {Label(other)} ({otherValue:yyyy.MM.dd HH:mm:ss}).");
        }
    }

    private static string Label(TimestampType type) => $"T{(int)type} ({type})";

    private static string ValidateIdentifier(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidMeasurementDataException($"A(z) {fieldName} megadása kötelező.");

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new InvalidMeasurementDataException($"A(z) {fieldName} legfeljebb {maxLength} karakter lehet.");

        return trimmed;
    }

    private static int ValidatePriority(int priority)
    {
        if (priority is < MinPriority or > MaxPriority)
            throw new InvalidMeasurementDataException(
                $"A prioritás {MinPriority} és {MaxPriority} közötti egész szám lehet (kapott: {priority}).");
        return priority;
    }
}
