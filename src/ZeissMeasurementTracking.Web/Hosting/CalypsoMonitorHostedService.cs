using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;

namespace ZeissMeasurementTracking.Web.Hosting;

/// <summary>Egy figyelt mappa állapota a felület számára.</summary>
public sealed record MonitorSourceStatus(string WatchDirectory, bool Available, DateTimeOffset? LastScanAt);

/// <summary>
/// A START/ZARAS fájlfigyelő(k) futtatása a webszerver háttérfeladataként (BackgroundService –
/// az ASP.NET Core része, nem kell hozzá NuGet). Mappánként egy CalypsoFileMonitor fut.
///
/// A mentéseket egy SemaphoreSlim sorba állítja: a JSON-tárolót egyszerre csak egy munkamenet írja,
/// így a párhuzamos figyelők nem ütköznek. Minden mentés saját DI-scope-ot kap.
/// </summary>
public sealed class CalypsoMonitorHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly CalypsoSettings _settings;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _storageGate = new(1, 1);
    private readonly List<CalypsoFileMonitor> _monitors = [];

    public CalypsoMonitorHostedService(IServiceScopeFactory scopeFactory, CalypsoSettings settings, IAppLogger logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
    }

    public IReadOnlyList<MonitorSourceStatus> GetStatus()
    {
        lock (_monitors)
        {
            return _settings.Monitor.PerDirectory()
                .Select((o, i) => i < _monitors.Count
                    ? new MonitorSourceStatus(Path.GetFullPath(o.WatchDirectory), _monitors[i].WatchDirectoryAvailable, _monitors[i].LastScanCompletedAt)
                    : new MonitorSourceStatus(Path.GetFullPath(o.WatchDirectory), Directory.Exists(o.WatchDirectory), null))
                .ToList();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        lock (_monitors)
        {
            foreach (var options in _settings.Monitor.PerDirectory())
                _monitors.Add(new CalypsoFileMonitor(options, IngestAsync, _logger));
        }

        try
        {
            await Task.WhenAll(_monitors.Select(m => m.RunAsync(stoppingToken)));
        }
        finally
        {
            lock (_monitors) _monitors.ForEach(m => m.Dispose());
        }
    }

    private async Task<Application.Contracts.IngestionResult> IngestAsync(Application.Contracts.CalypsoFileSnapshot snapshot, CancellationToken ct)
    {
        await _storageGate.WaitAsync(ct);
        try
        {
            using var scope = _scopeFactory.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ICalypsoEventIngestionService>().IngestAsync(snapshot, ct);
        }
        finally
        {
            _storageGate.Release();
        }
    }
}
