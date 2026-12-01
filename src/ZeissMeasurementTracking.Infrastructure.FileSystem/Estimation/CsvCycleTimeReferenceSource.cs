using System.Globalization;
using System.Text;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Services;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Estimation;

public enum CycleTimeUnit { Seconds = 0, Minutes = 1, TimeSpan = 2 }

/// <summary>
/// A vállalati ciklusidő-adatbázis exportjának (CSV) leírása. Minden oszlopnév konfigurálható,
/// mert az adatbázis szerkezetét még nem ismerjük. A ciklusidő megadható közvetlenül
/// (CycleTimeColumn), VAGY kezdő- és végidőpontként (StartColumn + EndColumn).
/// </summary>
public sealed class ReferenceCycleTimeOptions
{
    /// <summary>Az export útvonala. Üres = nincs referencia-adatbázis (csak saját előzmények).</summary>
    public string FilePath { get; init; } = "";

    public string Delimiter { get; init; } = ";";
    public string Encoding { get; init; } = "utf-8";

    /// <summary>Alkatrész oszlop. Ha DMC-t tartalmaz (nem cikkszámot), legyen PartColumnContainsDmc = true.</summary>
    public string PartColumn { get; init; } = "PartNumber";
    public bool PartColumnContainsDmc { get; init; } = false;

    /// <summary>Gép oszlop (opcionális; üres = a forrás nem tárol gépet).</summary>
    public string MachineColumn { get; init; } = "MachineId";

    public string CycleTimeColumn { get; init; } = "CycleTimeSeconds";
    public CycleTimeUnit CycleTimeUnit { get; init; } = CycleTimeUnit.Seconds;

    /// <summary>Ha a CycleTimeColumn nem létezik: kezdő/vég időpont oszlopok (pl. "2026.11.11 10:18:41").</summary>
    public string StartColumn { get; init; } = "StartDateTime";
    public string EndColumn { get; init; } = "EndDateTime";

    public string[] DateTimeFormats { get; init; } = ["yyyy.MM.dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy.MM.dd. HH:mm:ss"];
}

/// <summary>
/// Ciklusidő-minták a vállalati ciklusidő-adatbázis CSV-exportjából. Az átlagolást mi végezzük
/// (CycleTimeStatistics: átlag a kiugró értékek nélkül).
///
/// A fájlt csak akkor olvassa újra, ha megváltozott (módosítási idő), így elég rendszeresen
/// felülírni egy friss exporttal. Később ugyanezt az interfészt egy közvetlen SQL Server-es forrás
/// is megvalósíthatja, a becslő változtatása nélkül.
/// </summary>
public sealed class CsvCycleTimeReferenceSource : ICycleTimeSampleSource
{
    private readonly ReferenceCycleTimeOptions _options;
    private readonly PartKeyResolver _partKeys;
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private DateTime _loadedWriteTimeUtc = DateTime.MinValue;
    private IReadOnlyList<CycleTimeSample> _samples = [];
    private bool _missingLogged;

    static CsvCycleTimeReferenceSource() => System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public CsvCycleTimeReferenceSource(ReferenceCycleTimeOptions options, PartKeyResolver partKeys, IAppLogger logger)
    {
        _options = options;
        _partKeys = partKeys;
        _logger = logger;
    }

    public string Name => "Ciklusidő-adatbázis";
    public int Priority => 10;

    public Task<IReadOnlyList<CycleTimeSample>> GetSamplesAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.FilePath))
            return Task.FromResult<IReadOnlyList<CycleTimeSample>>([]);

        var path = Path.GetFullPath(_options.FilePath);
        lock (_lock)
        {
            if (!File.Exists(path))
            {
                if (!_missingLogged) _logger.Warn($"A ciklusidő-adatbázis exportja nem található: {path}. Csak saját előzményekből becslünk.");
                _missingLogged = true;
                return Task.FromResult<IReadOnlyList<CycleTimeSample>>([]);
            }
            _missingLogged = false;

            var writeTime = File.GetLastWriteTimeUtc(path);
            if (writeTime != _loadedWriteTimeUtc)
            {
                try
                {
                    _samples = Load(path);
                    _loadedWriteTimeUtc = writeTime;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
                {
                    // Pl. épp írják az exportot: a régi adatokkal dolgozunk tovább, és később újrapróbáljuk.
                    _logger.Warn($"A ciklusidő-export most nem olvasható ({ex.Message}); az előző adatokat használjuk.");
                }
            }
            return Task.FromResult(_samples);
        }
    }

    internal IReadOnlyList<CycleTimeSample> Load(string path)
    {
        var encoding = System.Text.Encoding.GetEncoding(_options.Encoding);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true);

        var header = reader.ReadLine() ?? throw new FormatException("Üres ciklusidő-export.");
        var columns = header.Split(_options.Delimiter).Select(c => c.Trim()).ToList();
        int Index(string name) => columns.FindIndex(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));

        var part = Index(_options.PartColumn);
        if (part < 0) throw new FormatException($"Hiányzó oszlop a ciklusidő-exportban: {_options.PartColumn}");
        var machine = Index(_options.MachineColumn);
        var cycle = Index(_options.CycleTimeColumn);
        var start = Index(_options.StartColumn);
        var end = Index(_options.EndColumn);
        if (cycle < 0 && (start < 0 || end < 0))
            throw new FormatException($"A ciklusidő-exportban kell egy '{_options.CycleTimeColumn}' oszlop, vagy '{_options.StartColumn}' + '{_options.EndColumn}'.");

        var samples = new List<CycleTimeSample>();
        var skipped = 0;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var f = line.Split(_options.Delimiter);
            string Field(int i) => i >= 0 && i < f.Length ? f[i].Trim() : "";

            var partValue = Field(part);
            var duration = cycle >= 0 ? ParseDuration(Field(cycle)) : ParseInterval(Field(start), Field(end));
            if (partValue.Length == 0 || duration is not { } d || d <= TimeSpan.Zero)
            {
                skipped++;
                continue;
            }

            var key = _options.PartColumnContainsDmc ? _partKeys.Resolve(partValue) : partValue;
            var machineValue = Field(machine);
            samples.Add(new CycleTimeSample(key, machineValue.Length == 0 ? null : machineValue, d));
        }

        _logger.Info($"Ciklusidő-adatbázis betöltve: {samples.Count} minta, {samples.Select(s => s.PartKey).Distinct().Count()} alkatrésztípus" +
                     (skipped > 0 ? $" ({skipped} hibás/üres sor kihagyva)." : "."));
        return samples;
    }

    private TimeSpan? ParseDuration(string text)
    {
        text = text.Replace(',', '.');
        return _options.CycleTimeUnit switch
        {
            CycleTimeUnit.Seconds when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) => TimeSpan.FromSeconds(s),
            CycleTimeUnit.Minutes when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) => TimeSpan.FromMinutes(m),
            CycleTimeUnit.TimeSpan when TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var t) => t,
            _ => null
        };
    }

    private TimeSpan? ParseInterval(string startText, string endText) =>
        DateTime.TryParseExact(startText, _options.DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s)
        && DateTime.TryParseExact(endText, _options.DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e)
            ? e - s
            : null;
}
