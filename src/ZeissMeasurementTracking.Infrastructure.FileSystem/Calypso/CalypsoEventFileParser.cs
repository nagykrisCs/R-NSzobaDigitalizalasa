using System.Globalization;
using System.Text;
using ZeissMeasurementTracking.Application.Contracts;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;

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
/// KÖZÖS parser a START.txt és a ZARAS.txt fájlhoz (a formátumuk azonos; az eseménytípust a
/// fájlnév adja meg, nem a tartalom).
///
/// Megerősített minta (ZARAS.txt):
///   12345600000000000000z01012600000001[TAB]10:33:41[TAB]192161
///   DMC (szöveg)                         idő (HH:mm:ss)  gépszám (szöveg)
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

    /// <summary>Bájtokból (a fájl pontos pillanatképéből) olvas; a BOM-ot felismeri és eldobja.</summary>
    public ParseResult Parse(byte[] content)
    {
        using var reader = new StreamReader(new MemoryStream(content), _encoding, detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd());
    }

    public ParseResult Parse(string content)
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
                records.Add(ParseLine(raw.TrimEnd(), lineNumber));
            }
            catch (FormatException ex)
            {
                errors.Add(new ParseError(lineNumber, raw, ex.Message));
            }
        }

        return new ParseResult(records, errors);
    }

    private CalypsoEventRecord ParseLine(string line, int lineNumber)
    {
        var fields = line.Split(_format.Delimiter);

        if (_format.ExpectedFieldCount > 0 && fields.Length != _format.ExpectedFieldCount)
            throw new FormatException($"{_format.ExpectedFieldCount} mező várt, {fields.Length} található (elválasztó: {Describe(_format.Delimiter)}).");

        var maxIndex = Math.Max(_format.DmcFieldIndex, Math.Max(_format.TimeFieldIndex, _format.MachineFieldIndex));
        if (fields.Length <= maxIndex)
            throw new FormatException($"Legalább {maxIndex + 1} mező szükséges, {fields.Length} található.");

        var dmc = fields[_format.DmcFieldIndex].Trim();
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
        "\t" => "TAB",
        " " => "szóköz",
        _ => $"'{delimiter}'"
    };
}
