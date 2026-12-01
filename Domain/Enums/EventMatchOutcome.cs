namespace ZeissMeasurementTracking.Domain.Enums;

/// <summary>Mi történt egy beérkezett START/END eseménnyel a párosítás során.</summary>
public enum EventMatchOutcome
{
    /// <summary>Még nincs feldolgozva.</summary>
    Pending = 0,

    /// <summary>START: új mérési ciklus (új MeasurementId) jött létre.</summary>
    NewMeasurementStarted = 1,

    /// <summary>END: egy nyitott START-hoz párosítva, a ciklus lezárult.</summary>
    EndMatchedToStart = 2,

    /// <summary>START: egy korábban beérkezett, pár nélküli END-hez párosítva (sorrenden kívüli érkezés).</summary>
    StartMatchedToEarlierEnd = 3,

    /// <summary>END: nincs hozzá START – pár nélküli mérés jött létre (StartMissing jelzéssel).</summary>
    OrphanEndRecorded = 4,

    /// <summary>Már feldolgozott esemény ismételt beérkezése – nem módosít semmit.</summary>
    Duplicate = 5,

    /// <summary>Az esemény nem dolgozható fel (pl. ellentmond a meglévő adatoknak). Az ok a Note mezőben.</summary>
    Rejected = 6
}
