namespace ZeissMeasurementTracking.Common;

/// <summary>
/// Az alkalmazás közös állandói. Minden réteg használhatja (a Common nem függ semmitől).
/// A változtatható értékek (mappák, adatfájl, port) NEM itt vannak, hanem az appsettings.json-ban.
/// </summary>
public static class AppConstants
{
    /// <summary>A beállításfájl neve (a program mappájában).</summary>
    public const string SettingsFileName = "appsettings.json";

    /// <summary>A webes felület statikus fájljai, a projekt gyökeréhez képest.</summary>
    public const string WebRootPath = "Infrastructure/Web/wwwroot";

    /// <summary>Alapértelmezett cím, ha a beállításokban nincs megadva.</summary>
    public const string DefaultUrl = "http://localhost:5080";

    /// <summary>A mérési ciklusok emberi olvasásra szánt azonosítójának előtagja (UID-0001).</summary>
    public const string UniqueIdPrefix = "UID-";

    /// <summary>Parancssori kapcsoló: a beépített tesztek futtatása a webszerver helyett.</summary>
    public const string SelfTestArgument = "--selftest";
}
