using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Common;
using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Infrastructure.Import;

/// <summary>
/// Soronként feldolgozható szöveges fájlok (CSV, TXT) közös absztrakt ősosztálya.
///
/// "Template Method" tervezési minta:
///  - az ősosztály írja meg a MINDIG UGYANOLYAN lépéseket (fájl ellenőrzése, sorok olvasása,
///    fejléc és üres sorok átugrása, hibák összegyűjtése sorszámmal);
///  - a leszármazott csak azt mondja meg, hogyan kell EGY sort értelmezni (ParseLine).
///
/// OOP – ÖRÖKLŐDÉS: a közös logika egyszer van megírva.
/// OOP – POLIMORFIZMUS: a ReadAsync az absztrakt ParseLine-t hívja, de futásidőben a
/// konkrét leszármazott (pl. DelimitedTextMeasurementImporter) változata fut le.
/// Egy későbbi CalypsoTxtImporter csak egy új leszármazott lesz.
/// </summary>
public abstract class TextFileMeasurementImporterBase : IMeasurementImporter
{
    public abstract string Name { get; }

    /// <summary>A kezelt fájlkiterjesztések (ponttal, pl. ".csv").</summary>
    protected abstract IReadOnlyCollection<string> SupportedExtensions { get; }

    /// <summary>Van-e fejlécsor a fájl elején. A leszármazott felülírhatja (virtual).</summary>
    protected virtual bool HasHeaderRow => true;

    public virtual bool CanImport(string filePath) =>
        SupportedExtensions.Contains(Path.GetExtension(filePath), StringComparer.OrdinalIgnoreCase);

    public async Task<ImportReadResult> ReadAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"A fájl nem található: {filePath}", filePath);

        var lines = await File.ReadAllLinesAsync(filePath, ct);
        var rows = new List<ImportedMeasurementRow>();
        var errors = new List<ImportError>();

        for (var index = HasHeaderRow ? 1 : 0; index < lines.Length; index++)
        {
            var lineNumber = index + 1;     // emberi sorszámozás 1-től
            var line = lines[index];
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#')) continue;

            try
            {
                rows.Add(new ImportedMeasurementRow(lineNumber, ParseLine(line)));
            }
            catch (FormatException ex)
            {
                errors.Add(new ImportError(lineNumber, ex.Message));
            }
        }

        return new ImportReadResult(rows, errors);
    }

    /// <summary>Egyetlen adatsor értelmezése. Formátumhiba esetén FormatException-t kell dobni.</summary>
    protected abstract CreateMeasurementRequest ParseLine(string line);

    /// <summary>Közös segédmetódus a leszármazottaknak: üres mező = hiányzó időbélyeg (null).</summary>
    protected static DateTime? ParseOptionalTimestamp(string field, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(field)) return null;
        if (TimestampFormat.TryParse(field, out var value)) return value;
        throw new FormatException($"Érvénytelen időpont a(z) {fieldName} mezőben: '{field.Trim()}'.");
    }
}
