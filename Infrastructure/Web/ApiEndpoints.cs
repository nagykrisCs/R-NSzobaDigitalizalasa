using System.Text.Json.Serialization;
using ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;
using ZeissMeasurementTracking.Application.UseCases.Measurements;
using ZeissMeasurementTracking.Application.UseCases.RoomMap;
using ZeissMeasurementTracking.Infrastructure.Configuration;
using ZeissMeasurementTracking.Infrastructure.Persistence;

namespace ZeissMeasurementTracking.Infrastructure.Web;

/// <summary>
/// A webszolgáltatás (REST API) végpontjai. Mind CSAK OLVASHATÓ – a felület és később a Power BI is ezeket hívja.
/// A végpontok vékonyak: csak továbbítják a kérést a megfelelő használati esetnek (Application).
/// </summary>
public static class ApiEndpoints
{
    public static IServiceCollection AddApiJson(this IServiceCollection services) =>
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // Mérőszobatérkép
        api.MapGet("/room", (IRoomStatusService room, CancellationToken ct) => room.GetSnapshotAsync(ct));

        // START/ZARAS eseménynapló
        api.MapGet("/events", (ICalypsoEventIngestionService ingestion, int? count, CancellationToken ct) =>
            ingestion.GetRecentEventsAsync(Math.Clamp(count ?? 25, 1, 200), ct));

        // Mérések (az öt időbélyeges modell) és átfutási idők
        api.MapGet("/measurements", async (IMeasurementService measurements, string? dmc, CancellationToken ct) =>
            string.IsNullOrWhiteSpace(dmc) ? await measurements.GetAllAsync(ct) : await measurements.GetByDmcIdAsync(dmc, ct));

        api.MapGet("/measurements/{id:int}", async (IMeasurementService measurements, int id, CancellationToken ct) =>
            await measurements.GetByIdAsync(id, ct) is { } m ? Results.Ok(m) : Results.NotFound());

        api.MapGet("/lead-time-summary", (IMeasurementService measurements, CancellationToken ct) =>
            measurements.GetLeadTimeSummaryAsync(ct));

        // Rendszerállapot (figyelt mappák, demo mód)
        api.MapGet("/status", (CalypsoMonitorHostedService monitor, JsonFileDatabase db, AppSettings settings) => new
        {
            ServerTime = DateTime.Now,
            settings.Web.MonitorEnabled,
            DemoMode = settings.Web.Demo.Enabled,
            RefreshSeconds = settings.Web.RefreshInterval.TotalSeconds,
            Sources = settings.Web.MonitorEnabled ? monitor.GetStatus() : [],
            DataFile = db.FilePath,
            CycleTimeDatabaseFile = string.IsNullOrWhiteSpace(settings.CycleTimeDatabase.FilePath) ? null : Path.GetFullPath(settings.CycleTimeDatabase.FilePath),
            CycleTimeDatabaseFileExists = !string.IsNullOrWhiteSpace(settings.CycleTimeDatabase.FilePath) && File.Exists(settings.CycleTimeDatabase.FilePath),
        });

        return app;
    }
}
