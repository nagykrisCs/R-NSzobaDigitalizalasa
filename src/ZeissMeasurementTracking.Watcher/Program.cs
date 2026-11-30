using System.Text;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Common;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Logging;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Persistence;

// ---------------------------------------------------------------------------------------------
// NuGet-MENTES CALYPSO figyelő (prototípus).
// Ugyanazt a Domain + Application logikát használja, mint a ConsoleApp, de EF Core / SQLite helyett
// egy JSON-fájlba ment. Ezért a vállalati proxy (HTTP 407) mellett is fordítható és futtatható.
//
// Használat:
//   dotnet run                          folyamatos figyelés (Ctrl+C: leállítás)
//   dotnet run -- --once                egyetlen ellenőrzési kör, majd kilépés
//   dotnet run -- --list [N]            az utolsó N mérés kiírása (alapértelmezés: 20)
//   dotnet run -- --settings <útvonal>  másik beállításfájl
// Composition Root: itt, kézzel kötjük össze az objektumokat (DI-konténer nélkül, mert az NuGet-csomag lenne).
// ---------------------------------------------------------------------------------------------

Console.OutputEncoding = Encoding.UTF8;

var settingsPath = GetOption(args, "--settings") ?? FindSettingsFile("calypso-settings.json");
CalypsoSettings settings;
try
{
    settings = CalypsoSettings.Load(settingsPath);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Beállítások nem olvashatók: {ex.Message}");
    return 1;
}

var logger = new ConsoleFileLogger(settings.Logging);
var database = new JsonFileDatabase(settings.JsonStore);
logger.Info($"Beállítások: {Path.GetFullPath(settingsPath)} | adatfájl: {database.FilePath}");

if (args.Contains("--list"))
{
    var count = int.TryParse(GetOption(args, "--list"), out var n) ? n : 20;
    await PrintMeasurementsAsync(database, count);
    return 0;
}

// Minden pillanatkép saját munkamenetet (unit of work) kap – hiba esetén eldobjuk, a fájl érintetlen marad.
IngestSnapshotAsync ingest = (snapshot, ct) =>
{
    var session = database.OpenSession();
    var service = new CalypsoEventIngestionService(session, session, session, settings.Ingestion, TimeProvider.System);
    return service.IngestAsync(snapshot, ct);
};

using var monitor = new CalypsoFileMonitor(settings.Monitor, ingest, logger);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;              // ne lője ki azonnal a folyamatot: tiszta leállás
    cts.Cancel();
};

if (args.Contains("--once"))
{
    await monitor.ScanOnceAsync(cts.Token);
    return 0;
}

logger.Info("Leállítás: Ctrl+C");
await monitor.RunAsync(cts.Token);
return 0;

// ---------------------------------------------------------------------------------------------

static string? GetOption(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("--") ? args[index + 1] : null;
}

static string FindSettingsFile(string fileName) =>
    File.Exists(fileName) ? fileName : Path.Combine(AppContext.BaseDirectory, fileName);

static async Task PrintMeasurementsAsync(JsonFileDatabase database, int count)
{
    var session = database.OpenSession();
    var all = await session.GetAllAsync();
    Console.WriteLine($"{"Azonosító",-10} {"DMC",-36} {"Gép",-8} {"START (T3)",-19} {"ZARAS (T4)",-19} {"Ciklusidő",10}  Jelzések");
    foreach (var m in all.TakeLast(count))
    {
        Console.WriteLine($"{MeasurementDto.FormatUniqueId(m.Id),-10} {m.DmcId,-36} {m.MachineId,-8} " +
                          $"{TimestampFormat.Format(m.StartedAt),-19} {TimestampFormat.Format(m.FinishedAt),-19} " +
                          $"{DurationFormat.Format(m.ActualCycleTime),10}  {(m.Issues == 0 ? "" : m.Issues.ToString())}");
    }
    Console.WriteLine($"Összesen: {all.Count} mérés");
}
