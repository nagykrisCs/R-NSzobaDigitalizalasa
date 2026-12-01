using ZeissMeasurementTracking.Domain.Common;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;

namespace ZeissMeasurementTracking.Domain.Entities;

/// <summary>
/// Egy CALYPSO által exportált nyers esemény (START.txt vagy ZARAS.txt egy sora), változtatás nélkül
/// eltárolva. Ez az "eseménynapló": a Measurement rekordok ebből épülnek fel, és ebből bármikor
/// újra is építhetők. Power BI szempontból is ez a legmegbízhatóbb forrás (minden beérkezett adat
/// látszik, a duplikátumok és elutasítások is).
///
/// Egy mérési ciklushoz (Measurement) jellemzően két esemény tartozik: egy Start és egy End.
/// </summary>
public class MeasurementEvent : Entity
{
    public const int SourceFileMaxLength = 260;
    public const int RawLineMaxLength = 1000;
    public const int NoteMaxLength = 1000;

    public MeasurementEventType EventType { get; private set; }
    public string DmcId { get; private set; } = string.Empty;
    public string MachineId { get; private set; } = string.Empty;

    /// <summary>A fájlban szereplő időpont (dátum nélkül), pontosan ahogy a CALYPSO kiírta.</summary>
    public TimeOnly RawTime { get; private set; }

    /// <summary>
    /// A teljes, dátummal kiegészített időpont. A dátum KIKÖVETKEZTETETT (a fájl nem tartalmazza),
    /// lásd ReferenceTime és IsDateUncertain.
    /// </summary>
    public DateTime EventTime { get; private set; }

    /// <summary>Az időpont, amelyhez képest a dátumot meghatároztuk (pl. a fájl utolsó módosítása).</summary>
    public DateTime ReferenceTime { get; private set; }

    /// <summary>Igaz, ha a fájlbeli idő és a referenciaidő eltérése meghaladta a tűréshatárt.</summary>
    public bool IsDateUncertain { get; private set; }

    /// <summary>A forrásfájl neve (pl. START.txt).</summary>
    public string SourceFile { get; private set; } = string.Empty;

    /// <summary>A nyers sor, változtatás nélkül (auditáláshoz, hibakereséshez).</summary>
    public string RawLine { get; private set; } = string.Empty;

    /// <summary>Mikor észlelte az alkalmazás az eseményt.</summary>
    public DateTime ReceivedAt { get; private set; }

    /// <summary>A mérési ciklus, amelyhez az eseményt párosítottuk (null, ha elutasított/duplikátum).</summary>
    public int? MeasurementId { get; private set; }
    public Measurement? Measurement { get; private set; }

    public EventMatchOutcome Outcome { get; private set; }

    /// <summary>Megjegyzés a feldolgozásról (pl. elutasítás oka).</summary>
    public string? Note { get; private set; }

    /// <summary>EF Core számára.</summary>
    private MeasurementEvent() { }

    public MeasurementEvent(
        MeasurementEventType eventType,
        string dmcId,
        string machineId,
        TimeOnly rawTime,
        DateTime eventTime,
        DateTime referenceTime,
        bool isDateUncertain,
        string sourceFile,
        string rawLine,
        DateTime receivedAt)
    {
        if (!Enum.IsDefined(eventType))
            throw new InvalidMeasurementDataException($"Ismeretlen eseménytípus: {eventType}.");

        // A dátum kikövetkeztethető, de a fájlbeli időpontot nem szabad megváltoztatni.
        if (TimeOnly.FromDateTime(eventTime) != rawTime)
            throw new InvalidMeasurementDataException(
                $"Az esemény időpontja ({eventTime:HH:mm:ss}) nem egyezik a fájlbeli idővel ({rawTime:HH:mm:ss}).");

        EventType = eventType;
        DmcId = DomainGuard.Identifier(dmcId, "DMC-azonosító", Measurement.DmcIdMaxLength);
        MachineId = DomainGuard.Identifier(machineId, "Gépazonosító", Measurement.MachineIdMaxLength);
        RawTime = rawTime;
        EventTime = eventTime;
        ReferenceTime = referenceTime;
        IsDateUncertain = isDateUncertain;
        SourceFile = DomainGuard.Text(sourceFile, "Forrásfájl", SourceFileMaxLength);
        RawLine = DomainGuard.Text(rawLine, "Nyers sor", RawLineMaxLength);
        ReceivedAt = receivedAt;
        Outcome = EventMatchOutcome.Pending;
    }

    /// <summary>Melyik időbélyeget tölti ki ez az esemény a mérésben.</summary>
    public TimestampType TargetTimestamp =>
        EventType == MeasurementEventType.Start ? TimestampType.Started : TimestampType.Finished;

    /// <summary>A párosítás eredményének rögzítése.</summary>
    public void RecordOutcome(EventMatchOutcome outcome, Measurement? measurement, string? note = null)
    {
        Outcome = outcome;
        Measurement = measurement;
        MeasurementId = measurement is { IsTransient: false } ? measurement.Id : null;
        Note = note is null ? null : DomainGuard.Text(note.Length > NoteMaxLength ? note[..NoteMaxLength] : note, "Megjegyzés", NoteMaxLength);
    }
}
