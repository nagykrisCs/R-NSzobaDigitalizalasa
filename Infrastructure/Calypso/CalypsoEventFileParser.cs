using System.Globalization;
using System.Text;
using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Infrastructure.Calypso;

/// <summary>Egy formailag hibás sor.</summary>
public sealed record ParseError(int LineNumber, string RawLine, string Message)
{
    public override string ToString() => $"{LineNumber}. sor: {Message} | '{RawLine}'";
}

public sealed record ParseResult(IReadOnlyList<CalypsoEventRecord> Records, IReadOnlyList<ParseError> Errors)
{
    public bool IsEmpty => Records.Count == 0 && Errors.Count == 0;
}

/// <summary>
/// KÖZÖS parser a START és az END fájlokhoz (a formátumuk azonos; az eseménytípust a fájlnév adja).
///
/// Megerősített formátum (2026.12.):
///   fájl:     12345600000000000000z01012600000001start.txt   (a DMC a fájlnévben – fiktív példa)
///   tartalom: "14:33:51                192161                   "  (idő, szóközök, gépszám)
/// A régi, fix nevű formátum (DMC a tartalomban, TAB-bal elválasztva) beállítással továbbra is olvasható.
///
/// A DMC-t és a gépszámot SZÖVEGKÉNT kezeljük (vezető nullák, betűk megmaradnak).
/// Az időt TimeOnly-ként, explicit formátummal olvassuk. A fájl nem tartalmaz dátumot – azt
/// a feldolgozás során az EventDateResolver határozza meg.
/// Több sor is lehet a fájlban: minden nem üres sor egy esemény.
/// </summary>
public sealed class CalypsoEventFileParser
{
    private readonly CalypsoLineFormatOptions _format;
    private readonly Encoding _encoding;

    // A Windows kódlapok (pl. windows-1250) a .NET-be beépített szolgáltatóból érhetők el, csak regisztrálni kell.
    static CalypsoEventFileParser() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public CalypsoEventFileParser(CalypsoLineFormatOptions format)
    {
        if (string.IsNullOrEmpty(format.Delimiter))
            throw new ArgumentException("A mezőelválasztó nem lehet üres.", nameof(format));
        if (format.TimeFormats.Length == 0)
            throw new ArgumentException("Legalább egy időformátumot meg kell adni.", nameof(format));

        _format = format;
        _encoding = Encoding.GetEncoding(format.Encoding);
    }

    /// <summary>
    /// Bájtokból (a fájl pontos pillanatképéből) olvas; a BOM-ot felismeri és eldobja.
    /// <paramref name="dmcFromFileName"/>: a fájlnévből kiolvasott DMC (ha a DMC nem a tartalomban van).
    /// </summary>
    public ParseResult Parse(byte[] content, string? dmcFromFileName = null)
    {
        using var reader = new StreamReader(new MemoryStream(content), _encoding, detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd(), dmcFromFileName);
    }

    public ParseResult Parse(string content, string? dmcFromFileName = null)
    {
        var records = new List<CalypsoEventRecord>();
        var errors = new List<ParseError>();

        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;   // üres sor / záró sortörés

            var lineNumber = i + 1;
            try
            {
                records.Add(ParseLine(raw.TrimEnd(), lineNumber, dmcFromFileName));
            }
            catch (FormatException ex)
            {
                errors.Add(new ParseError(lineNumber, raw, ex.Message));
            }
        }

        return new ParseResult(records, errors);
    }

    private CalypsoEventRecord ParseLine(string line, int lineNumber, string? dmcFromFileName)
    {
        var fields = _format.Delimiter == CalypsoLineFormatOptions.Whitespace
            ? line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)     // egy vagy több szóköz/tab
            : line.Split(_format.Delimiter);

        if (_format.ExpectedFieldCount > 0 && fields.Length != _format.ExpectedFieldCount)
            throw new FormatException($"{_format.ExpectedFieldCount} mező várt, {fields.Length} található (elválasztó: {Describe(_format.Delimiter)}).");

        var maxIndex = Math.Max(_format.DmcFieldIndex, Math.Max(_format.TimeFieldIndex, _format.MachineFieldIndex));
        if (fields.Length <= maxIndex)
            throw new FormatException($"Legalább {maxIndex + 1} mező szükséges, {fields.Length} található.");

        var dmc = _format.DmcFieldIndex >= 0
            ? fields[_format.DmcFieldIndex].Trim()
            : dmcFromFileName?.Trim() ?? throw new FormatException("A DMC nincs a tartalomban, és a fájlnévből sem olvasható ki.");
        var timeText = fields[_format.TimeFieldIndex].Trim();
        var machine = fields[_format.MachineFieldIndex].Trim();

        if (dmc.Length == 0) throw new FormatException("Üres DMC-mező.");
        if (machine.Length == 0) throw new FormatException("Üres gépszám-mező.");

        if (!TimeOnly.TryParseExact(timeText, _format.TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new FormatException($"Érvénytelen időpont: '{timeText}' (elvárt: {string.Join(" | ", _format.TimeFormats)}).");

        return new CalypsoEventRecord(dmc, time, machine, line, lineNumber);
    }

    private static string Describe(string delimiter) => delimiter switch
    {
        CalypsoLineFormatOptions.Whitespace => "szóköz/tab",
        "\t" => "TAB",
        " " => "szóköz",
        _ => $"'{delimiter}'"
    };
}
