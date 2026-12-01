using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Infrastructure.Configuration;
using ZeissMeasurementTracking.Infrastructure.Web;

namespace ZeissMeasurementTracking.Infrastructure.Demo;

/// <summary>
/// BEMUTATÓ MÓD – csak fiktív adatok. Úgy viselkedik, mint gépenként egy CALYPSO: a gép mappájába
/// START.txt-t ír a mérés kezdetén, ZARAS.txt-t a végén (felülírva az előzőt). Így a teljes lánc
/// (fájl → figyelő → párosítás → becslés → térkép) valós időben kipróbálható.
///
/// A szimulált alkatrésztípusok várható idejei megegyeznek a demo-data/cycle-times.demo.csv-vel,
/// kivéve két típust: az egyikre csak saját előzmény lesz, a másikra semmilyen adat (→ "nincs becslés").
/// Néha a ZARAS "elveszik", és néha egy mérés túllépi a várható időt – hogy ezek az esetek is láthatók legyenek.
/// </summary>
public sealed class DemoCalypsoSimulator : BackgroundService
{
    private static readonly (string PartKey, double Minutes)[] Parts =
    [
        ("9900100001", 6), ("9900100002", 12), ("9900100003", 18),
        ("9900200001", 25), ("9900200002", 4),
        ("9900300001", 3),    // nincs a ciklusidő-adatbázisban → saját előzményekből tanul
        ("9900399999", 7),    // új alkatrész: semmilyen adat → "nincs becslés"
    ];

    private readonly AppSettings _settings;
    private readonly DemoOptions _demo;
    private readonly IAppLogger _logger;
    private readonly Random _random = new(20261201);
    private int _serial;

    public DemoCalypsoSimulator(AppSettings settings, IAppLogger logger)
    {
        _settings = settings;
        _demo = settings.Web.Demo;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Két üzemmód, a figyelő beállítása szerint:
        //  - közös fájl (WatchDirectories üres): minden gép ugyanabba a START.txt / ZARAS.txt-be ír, felülírva egymást;
        //  - gépenkénti mappa (WatchDirectories): minden gép a saját, gépszámmal elnevezett mappájába ír.
        var monitor = _settings.CalypsoMonitor;
        var sharedFile = monitor.WatchDirectories.Count == 0;
        var machines = _settings.Room.Machines
            .Select(m => (m.MachineId, Directory: sharedFile
                ? monitor.WatchDirectory
                : monitor.WatchDirectories.FirstOrDefault(d =>
                    string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(d)), m.MachineId, StringComparison.OrdinalIgnoreCase))))
            .Where(m => m.Directory is not null)
            .ToList();

        if (machines.Count == 0)
        {
            _logger.Warn("Demo: nincs olyan gép, amelynek mappája (WatchDirectories) a gépszámmal egyezik – a szimulátor nem indul.");
            return;
        }

        _logger.Warn($"DEMO MÓD: fiktív START/ZARAS fájlok írása {machines.Count} géphez " +
                     (sharedFile ? $"egy KÖZÖS fájlba ({Path.GetFullPath(monitor.WatchDirectory)})" : "gépenkénti mappákba") +
                     ". Éles használatnál kapcsold ki (appsettings.json → Web.Demo.Enabled = false)!");
        await Task.WhenAll(machines.Select((m, i) => SimulateMachineAsync(m.MachineId, m.Directory!, i, stoppingToken)));
    }

    private async Task SimulateMachineAsync(string machineId, string directory, int index, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        var firstRound = true;

        // A gépek ne pontosan egyszerre induljanak: közös fájlnál az egyszerre írt START-ok felülírnák egymást
        // (a valóságban is így van – ezért a demóban is csak akkor ütköznek, ha véletlenül közel esnek).
        await DelayAsync(TimeSpan.FromSeconds(index * 4), ct);

        while (!ct.IsCancellationRequested)
        {
            // Melyik alkatrész, és mennyi ideig tart (a várható idő 85–120%-a, ritkán 150%: túllépés).
            var (partKey, minutes) = Parts[(index + _random.Next(Parts.Length)) % Parts.Length];
            var factor = _random.NextDouble() < 0.12 ? 1.5 : 0.85 + _random.NextDouble() * 0.35;
            var duration = TimeSpan.FromMinutes(minutes * factor * _demo.TimeScale);
            var dmc = $"{partKey}0000000000z{DateTime.Now:yyMMdd}{Interlocked.Increment(ref _serial):D8}";

            // Induláskor a gépek egy része már "mér" (visszadátumozott START), egy része szabad.
            var start = DateTime.Now;
            if (firstRound)
            {
                if (index % 4 == 3) { await DelayAsync(TimeSpan.FromSeconds(20), ct); start = DateTime.Now; }
                else start -= duration * (0.15 + _random.NextDouble() * 0.7);
                firstRound = false;
            }

            WriteEvent(Path.Combine(directory, _settings.CalypsoMonitor.StartFileName), dmc, start, machineId);

            var end = start + duration;
            await DelayAsync(end - DateTime.Now, ct);

            // ~5%: a ZARAS elveszik (pl. a fájlt felülírták, mielőtt beolvastuk volna).
            if (_random.NextDouble() >= 0.05)
                WriteEvent(Path.Combine(directory, _settings.CalypsoMonitor.EndFileName), dmc, DateTime.Now, machineId);

            // Szünet a következő alkatrészig (rakodás).
            await DelayAsync(TimeSpan.FromSeconds((20 + _random.Next(70)) * Math.Max(_demo.TimeScale, 0.2)), ct);
        }
    }

    private readonly object _fileLock = new();

    /// <summary>
    /// Egy esemény kiírása (felülírva az előzőt), ahogy a CALYPSO teszi. Közös fájlnál a gépek egymás
    /// eseményeit is felülírják – pont ez a valós kockázat, amit a demóban is látni kell.
    /// </summary>
    private void WriteEvent(string path, string dmc, DateTime time, string machineId)
    {
        lock (_fileLock)   // csak a szimulátor saját párhuzamos írásai ne ütközzenek (IOException)
        {
            try
            {
                File.WriteAllText(path, $"{dmc}\t{time:HH:mm:ss}\t{machineId}\r\n");
                File.SetLastWriteTime(path, time);
            }
            catch (IOException ex)
            {
                _logger.Warn($"Demo: {Path.GetFileName(path)} most nem írható ({ex.Message}).");
            }
        }
    }

    private static async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        if (delay > TimeSpan.Zero)
        {
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { }
        }
    }
}
