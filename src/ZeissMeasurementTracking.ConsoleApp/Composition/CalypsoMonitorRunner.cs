using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;

namespace ZeissMeasurementTracking.ConsoleApp.Composition;

/// <summary>
/// A fájlfigyelő elindítása SQLite/EF Core tárolóval. Minden feldolgozott pillanatkép saját DI-scope-ot
/// (és így saját DbContext-et) kap: egy sikertelen mentés után a következő próbálkozás tiszta állapotból indul.
/// </summary>
public sealed class CalypsoMonitorRunner(IServiceScopeFactory scopeFactory, CalypsoSettings settings, IAppLogger logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        IngestSnapshotAsync ingest = async (snapshot, token) =>
        {
            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ICalypsoEventIngestionService>();
            return await service.IngestAsync(snapshot, token);
        };

        using var monitor = new CalypsoFileMonitor(settings.Monitor, ingest, logger);
        await monitor.RunAsync(ct);
    }
}
