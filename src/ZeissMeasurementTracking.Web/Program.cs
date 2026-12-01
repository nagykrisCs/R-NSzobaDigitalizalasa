using System.Text;
using System.Text.Json.Serialization;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Estimation;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Logging;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Persistence;
using ZeissMeasurementTracking.Web.Demo;
using ZeissMeasurementTracking.Web.Hosting;

// ---------------------------------------------------------------------------------------------
// Digitális mérőszobatérkép – webes felület.
//
// NuGet-MENTES: az ASP.NET Core a .NET része (Microsoft.AspNetCore.App keretrendszer), a felület
// pedig sima HTML/CSS/JavaScript (wwwroot), npm és külső CDN nélkül. A proxy mellett is fordítható.
//
// Ez a folyamat egyben a START/ZARAS figyelő is (háttérfeladat), és a JSON-tárolót használja.
// Később SQL Serverre váltáskor csak a tároló-regisztráció (lent) változik.
// Composition Root: itt kötjük össze a rétegeket.
// ---------------------------------------------------------------------------------------------

Console.OutputEncoding = Encoding.UTF8;

// Gyökérmappa: fejlesztéskor (dotnet run) a projektmappa, telepítve (publish / Windows-szolgáltatás,
// ahol a munkakönyvtár pl. C:\Windows\System32) a program saját mappája.
var root = Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"))
    ? Directory.GetCurrentDirectory()
    : AppContext.BaseDirectory;
Directory.SetCurrentDirectory(root);   // a beállításokban lévő relatív utak ehhez képest értendők

var settingsPath = Path.Combine(root, "calypso-settings.json");
var calypso = CalypsoSettings.Load(settingsPath);
var web = WebSettings.Load(settingsPath);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = root,
});
if (!string.IsNullOrWhiteSpace(web.Urls)) builder.WebHost.UseUrls(web.Urls);

var services = builder.Services;

// --- beállítások (a calypso-settings.json szekciói) ---
services.AddSingleton(calypso);
services.AddSingleton(web);
services.AddSingleton(calypso.Ingestion);
services.AddSingleton(calypso.Estimation);
services.AddSingleton(calypso.Room);
services.AddSingleton(calypso.ReferenceCycleTimes);
services.AddSingleton(TimeProvider.System);
services.AddSingleton<IAppLogger>(_ => new ConsoleFileLogger(calypso.Logging));

// --- tároló: JSON-fájl (NuGet-mentes). Kérésenként (scope) egy munkamenet. ---
services.AddSingleton(_ => new JsonFileDatabase(calypso.JsonStore));
services.AddScoped(sp => sp.GetRequiredService<JsonFileDatabase>().OpenSession());
services.AddScoped<IMeasurementRepository>(sp => sp.GetRequiredService<JsonStoreSession>());
services.AddScoped<IMeasurementEventRepository>(sp => sp.GetRequiredService<JsonStoreSession>());
services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<JsonStoreSession>());

// --- Application szolgáltatások ---
services.AddSingleton<PartKeyResolver>();
services.AddSingleton<ICycleTimeSampleSource, CsvCycleTimeReferenceSource>();   // 1. ciklusidő-adatbázis (export)
services.AddScoped<ICycleTimeSampleSource, HistoryCycleTimeSource>();           // 2. saját előzmények
services.AddScoped<IRoomStatusService, RoomStatusService>();
services.AddScoped<ICalypsoEventIngestionService, CalypsoEventIngestionService>();

// --- háttérfeladatok ---
services.AddSingleton<CalypsoMonitorHostedService>();
if (web.MonitorEnabled) services.AddHostedService(sp => sp.GetRequiredService<CalypsoMonitorHostedService>());
if (web.Demo.Enabled) services.AddHostedService<DemoCalypsoSimulator>();

services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// --- API ---
app.MapGet("/api/room", (IRoomStatusService room, CancellationToken ct) => room.GetSnapshotAsync(ct));

app.MapGet("/api/events", (ICalypsoEventIngestionService ingestion, int? count, CancellationToken ct) =>
    ingestion.GetRecentEventsAsync(Math.Clamp(count ?? 25, 1, 200), ct));

app.MapGet("/api/status", (CalypsoMonitorHostedService monitor, JsonFileDatabase db) => new
{
    ServerTime = DateTime.Now,
    web.MonitorEnabled,
    DemoMode = web.Demo.Enabled,
    RefreshSeconds = web.RefreshInterval.TotalSeconds,
    Sources = web.MonitorEnabled ? monitor.GetStatus() : [],
    DataFile = db.FilePath,
    ReferenceFile = string.IsNullOrWhiteSpace(calypso.ReferenceCycleTimes.FilePath) ? null : Path.GetFullPath(calypso.ReferenceCycleTimes.FilePath),
    ReferenceFileExists = !string.IsNullOrWhiteSpace(calypso.ReferenceCycleTimes.FilePath) && File.Exists(calypso.ReferenceCycleTimes.FilePath),
});

app.Run();
