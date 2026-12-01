namespace ZeissMeasurementTracking.Application.Options;

/// <summary>Honnan vegyük a dátumot, ha a TXT-fájl csak időt (HH:mm:ss) tartalmaz.</summary>
public enum DateReferenceSource
{
    /// <summary>
    /// A forrásfájl utolsó módosításának ideje (alapértelmezett). A CALYPSO az esemény pillanatában
    /// írja a fájlt, és ez az időpont az alkalmazás leállása/újraindítása után is megmarad.
    /// </summary>
    FileLastWriteTime = 0,

    /// <summary>Az az időpont, amikor az alkalmazás észlelte a fájlt (csak ha a fájlidő megbízhatatlan).</summary>
    DetectionTime = 1
}

/// <summary>A dátum-kikövetkeztetés beállításai.</summary>
public sealed class EventDateResolutionOptions
{
    public DateReferenceSource ReferenceSource { get; init; } = DateReferenceSource.FileLastWriteTime;

    /// <summary>
    /// Ha a fájlbeli idő és a referenciaidő ennél jobban eltér, az esemény "bizonytalan dátumú"
    /// jelzést kap (DateUncertain). Az esemény ettől még feldolgozásra kerül.
    /// </summary>
    public TimeSpan MaxReferenceDeviation { get; init; } = TimeSpan.FromMinutes(15);
}

/// <summary>A START/ZARAS feldolgozás (párosítás) beállításai.</summary>
public sealed class CalypsoIngestionOptions
{
    /// <summary>
    /// Ennél hosszabb mérési ciklust nem feltételezünk: egy END csak az ennél nem régebbi STARThoz
    /// párosítható. Védi a rendszert attól, hogy egy napokkal korábbi, pár nélküli STARThoz kössön.
    /// </summary>
    public TimeSpan MaxCycleDuration { get; init; } = TimeSpan.FromHours(12);

    /// <summary>
    /// Ha egy gépen új START érkezik, a gép korábbi nyitott méréseit EndMissing jelzéssel látjuk el
    /// (feltételezés: egy gép egyszerre egy alkatrészt mér). A jelzés megszűnik, ha az END később megérkezik.
    /// </summary>
    public bool FlagOpenMeasurementsOnNewStart { get; init; } = true;

    public EventDateResolutionOptions DateResolution { get; init; } = new();
}
