using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>
/// Bővítési pont a külső adatforrásokhoz (CSV/TXT most; CALYPSO TXT, Excel, PDF, SQL később).
///
/// OOP – POLIMORFIZMUS: a MeasurementService az összes regisztrált importert ezen az
/// interfészen keresztül látja, és nem tudja (nem is kell tudnia), melyik konkrét osztály
/// dolgozza fel a fájlt. Új forrás = új osztály + egy sor regisztráció, az üzleti logika változatlan.
///
/// Az importer csak BEOLVAS és nyers adatsorokat ad vissza; a validáció és a mentés
/// a szolgáltatásban, a domain szabályai szerint történik.
/// </summary>
public interface IMeasurementImporter
{
    /// <summary>Az importer emberi olvasásra szánt neve (naplózáshoz, kijelzéshez).</summary>
    string Name { get; }

    /// <summary>Igaz, ha ez az importer fel tudja dolgozni a megadott fájlt (pl. kiterjesztés alapján).</summary>
    bool CanImport(string filePath);

    Task<ImportReadResult> ReadAsync(string filePath, CancellationToken ct = default);
}
