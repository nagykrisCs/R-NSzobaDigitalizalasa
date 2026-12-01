namespace ZeissMeasurementTracking.Domain.Enums;

/// <summary>
/// Adatminőségi jelzések egy méréshez. [Flags]: egyszerre több is fennállhat
/// (bitenként tárolva egyetlen egész számban, pl. 1 | 4 = 5).
/// </summary>
[Flags]
public enum MeasurementIssues
{
    None = 0,

    /// <summary>Van END (ZARAS), de nem érkezett hozzá START.</summary>
    StartMissing = 1,

    /// <summary>
    /// Nyitott mérés, és ugyanazon a gépen már egy újabb START érkezett – valószínűleg a ZARAS
    /// elveszett (pl. a fájlt felülírták, mielőtt az alkalmazás beolvasta volna).
    /// </summary>
    EndMissing = 2,

    /// <summary>A TXT nem tartalmaz dátumot; a kikövetkeztetett dátum bizonytalan (lásd EventDateResolver).</summary>
    DateUncertain = 4,

    /// <summary>Egymásnak ellentmondó események (pl. két különböző END ugyanahhoz a STARThoz).</summary>
    ConflictingEvents = 8
}
