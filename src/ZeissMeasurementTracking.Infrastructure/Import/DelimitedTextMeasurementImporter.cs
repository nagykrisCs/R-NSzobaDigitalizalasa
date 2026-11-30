using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Infrastructure.Import;

/// <summary>
/// Pontosvesszővel tagolt CSV/TXT importer (a magyar Excel alapértelmezett CSV-elválasztója a ';').
///
/// Elvárt oszlopsorrend (fejléccel):
/// DmcId;MachineId;Priority;RegisteredAt;ArrivedAt;StartedAt;FinishedAt;ConfirmedAt
///
/// Ez NEM a CALYPSO formátuma (azt még nem ismerjük), hanem a prototípus saját formátuma.
/// A valódi CALYPSO TXT-hez egy új, a TextFileMeasurementImporterBase-ből származó osztály kell.
/// </summary>
public sealed class DelimitedTextMeasurementImporter : TextFileMeasurementImporterBase
{
    private const char Delimiter = ';';
    private const int ExpectedColumnCount = 8;

    public override string Name => "Pontosvesszős CSV/TXT importer";

    protected override IReadOnlyCollection<string> SupportedExtensions { get; } = [".csv", ".txt"];

    protected override CreateMeasurementRequest ParseLine(string line)
    {
        var f = line.Split(Delimiter);
        if (f.Length != ExpectedColumnCount)
            throw new FormatException($"{ExpectedColumnCount} oszlop várt, {f.Length} található.");

        // Üres prioritás megengedett (ismeretlen); ha meg van adva, egész számnak kell lennie.
        int? priority = null;
        if (!string.IsNullOrWhiteSpace(f[2]))
        {
            if (!int.TryParse(f[2].Trim(), out var parsed))
                throw new FormatException($"Érvénytelen prioritás: '{f[2].Trim()}'.");
            priority = parsed;
        }

        return new CreateMeasurementRequest(
            DmcId: f[0],
            MachineId: f[1],
            Priority: priority,
            RegisteredAt: ParseOptionalTimestamp(f[3], "RegisteredAt"),
            ArrivedAt: ParseOptionalTimestamp(f[4], "ArrivedAt"),
            StartedAt: ParseOptionalTimestamp(f[5], "StartedAt"),
            FinishedAt: ParseOptionalTimestamp(f[6], "FinishedAt"),
            ConfirmedAt: ParseOptionalTimestamp(f[7], "ConfirmedAt"));
    }
}
