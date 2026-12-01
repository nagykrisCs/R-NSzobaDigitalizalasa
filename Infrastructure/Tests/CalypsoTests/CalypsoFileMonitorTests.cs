using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;
using ZeissMeasurementTracking.Infrastructure.Calypso;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

/// <summary>
/// A fájlfigyelő integrációs tesztjei valódi ideiglenes mappákkal és JSON-tárolóval.
/// A ScanOnceAsync egy ellenőrzési kört futtat, így a tesztek determinisztikusak (nincs időzítőfüggés).
/// </summary>
public sealed class CalypsoFileMonitorTests : IDisposable
{
    private const string Dmc = "12345600000000000000z01012600000001";
    private readonly string _root = Directory.CreateTempSubdirectory("calypso-monitor-test").FullName;
    private readonly ListLogger _logger = new();

    private string ExportDir => Path.Combine(_root, "export");
    private string WorkDir => Path.Combine(_root, "work");
    private string StartFile => Path.Combine(ExportDir, "START.txt");
    private string EndFile => Path.Combine(ExportDir, "ZARAS.txt");
    private JsonFileDatabase Database => new(new JsonStoreOptions { FilePath = Path.Combine(_root, "data.json") });

    public CalypsoFileMonitorTests() => Directory.CreateDirectory(ExportDir);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CalypsoMonitorOptions Options(SourceFileHandling handling = SourceFileHandling.KeepSource,
        bool allowRemoval = false, bool archive = true, TimeSpan? grace = null) => new()
    {
        WatchDirectory = ExportDir,
        WorkDirectory = WorkDir,
        SourceFileHandling = handling,
        AllowSourceFileRemoval = allowRemoval,
        ArchiveProcessedFiles = archive,
        StabilityDelay = TimeSpan.Zero,
        RetryDelay = TimeSpan.Zero,
        IncompleteContentGracePeriod = grace ?? TimeSpan.FromSeconds(10)
    };

    private CalypsoFileMonitor Monitor(CalypsoMonitorOptions options, IngestSnapshotAsync? ingest = null) =>
        new(options, ingest ?? JsonIngest, _logger);

    private Task<IngestionResult> JsonIngest(CalypsoFileSnapshot snapshot, CancellationToken ct)
    {
        var session = Database.OpenSession();
        return new CalypsoEventIngestionService(session, session, session, new CalypsoIngestionOptions(), TimeProvider.System)
            .IngestAsync(snapshot, ct);
    }

    /// <summary>Fájl írása úgy, ahogy a CALYPSO tenné; a módosítási idő a sorban lévő időhöz igazítva (múltbeli).</summary>
    private static void WriteCalypsoFile(string path, string time, string dmc = Dmc, string machine = "192161", string? rawContent = null)
    {
        File.WriteAllText(path, rawContent ?? $"{dmc}\t{time}\t{machine}\r\n");
        File.SetLastWriteTime(path, new DateTime(2026, 11, 11) + TimeOnly.ParseExact(time, "HH:mm:ss").ToTimeSpan());
    }

    private string[] Files(string sub) =>
        Directory.Exists(Path.Combine(WorkDir, sub))
            ? Directory.GetFiles(Path.Combine(WorkDir, sub), "*.txt", SearchOption.AllDirectories)
            : [];

    private async Task<int> MeasurementCountAsync() => (await Database.OpenSession().GetAllAsync()).Count;

    [Fact]
    public async Task KeepSource_ProcessesBothFiles_ArchivesCopies_LeavesSourceUntouched()
    {
        WriteCalypsoFile(StartFile, "10:18:41");
        WriteCalypsoFile(EndFile, "10:33:41");
        var originalStart = File.ReadAllBytes(StartFile);

        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        var m = Assert.Single(await Database.OpenSession().GetAllAsync());
        Assert.Equal(TimeSpan.FromMinutes(15), m.ActualCycleTime);
        Assert.Equal(originalStart, File.ReadAllBytes(StartFile));     // a forrás érintetlen
        Assert.True(File.Exists(EndFile));
        Assert.Equal(2, Files("archive").Length);
        Assert.Empty(Files("inbox"));
    }

    [Fact]
    public async Task Restart_WithUnchangedSourceFiles_CreatesNoDuplicates()
    {
        WriteCalypsoFile(StartFile, "10:18:41");
        WriteCalypsoFile(EndFile, "10:33:41");

        using (var first = Monitor(Options())) await first.ScanOnceAsync();
        using (var afterRestart = Monitor(Options()))
        {
            await afterRestart.ScanOnceAsync();
            await afterRestart.ScanOnceAsync();
        }

        Assert.Equal(1, await MeasurementCountAsync());
        Assert.Equal(2, Files("archive").Length);
    }

    [Fact]
    public async Task OverwrittenStartFile_EachVersionIsCapturedOnce()
    {
        using var monitor = Monitor(Options());

        WriteCalypsoFile(StartFile, "10:00:00", dmc: "PART-A");
        await monitor.ScanOnceAsync();
        WriteCalypsoFile(StartFile, "10:20:00", dmc: "PART-B");      // a CALYPSO felülírja
        await monitor.ScanOnceAsync();

        var all = await Database.OpenSession().GetAllAsync();
        Assert.Equal(["PART-A", "PART-B"], all.Select(m => m.DmcId));
    }

    [Fact]
    public async Task StorageFailure_KeepsFileInInbox_AndCaptureContinues_ThenRetrySucceeds()
    {
        var storageUp = false;
        Task<IngestionResult> FlakyIngest(CalypsoFileSnapshot s, CancellationToken ct) =>
            storageUp ? JsonIngest(s, ct) : throw new IOException("adatbázis nem elérhető");

        using var monitor = Monitor(Options(), FlakyIngest);

        WriteCalypsoFile(StartFile, "10:00:00", dmc: "PART-A");
        await monitor.ScanOnceAsync();
        WriteCalypsoFile(StartFile, "10:20:00", dmc: "PART-B");     // közben felülírták – nem veszhet el
        await monitor.ScanOnceAsync();

        Assert.Equal(2, Files("inbox").Length);
        Assert.Empty(Files("archive"));
        Assert.Equal(0, await MeasurementCountAsync());

        storageUp = true;
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Equal(2, Files("archive").Length);
        Assert.Equal(2, await MeasurementCountAsync());
    }

    [Fact]
    public async Task IncompleteContent_IsNotCapturedDuringGracePeriod()
    {
        File.WriteAllText(StartFile, $"{Dmc}\t10:1");                // félig kiírt sor, épp most
        using var monitor = Monitor(Options(grace: TimeSpan.FromMinutes(5)));
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("errors"));

        File.WriteAllText(StartFile, $"{Dmc}\t10:18:41\t192161");     // az írás befejeződött
        await monitor.ScanOnceAsync();
        Assert.Equal(1, await MeasurementCountAsync());
    }

    [Fact]
    public async Task InvalidContent_AfterGracePeriod_GoesToErrors_AndIsNotRetriedForever()
    {
        WriteCalypsoFile(StartFile, "10:00:00", rawContent: "valami teljesen más formátum");
        using var monitor = Monitor(Options(grace: TimeSpan.Zero));
        await monitor.ScanOnceAsync();
        await monitor.ScanOnceAsync();

        Assert.Single(Files("errors"));
        Assert.Equal(0, await MeasurementCountAsync());
        Assert.True(File.Exists(StartFile));
    }

    [Fact]
    public async Task EmptyFile_IsIgnored()
    {
        File.WriteAllText(StartFile, "");
        File.SetLastWriteTime(StartFile, DateTime.Now.AddMinutes(-1));
        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("errors"));
    }

    [Fact]
    public async Task MoveSource_WithoutExplicitPermission_DoesNotTouchSource()
    {
        WriteCalypsoFile(StartFile, "10:18:41");
        using var monitor = Monitor(Options(SourceFileHandling.MoveSource, allowRemoval: false));
        await monitor.ScanOnceAsync();

        Assert.True(File.Exists(StartFile));
        Assert.Equal(1, await MeasurementCountAsync());
        Assert.Contains(_logger.Entries, e => e.Message.Contains("AllowSourceFileRemoval = false"));
    }

    [Fact]
    public async Task MoveSource_WithPermission_RemovesSource_AfterSafeCapture()
    {
        WriteCalypsoFile(StartFile, "10:18:41");
        using var monitor = Monitor(Options(SourceFileHandling.MoveSource, allowRemoval: true));
        await monitor.ScanOnceAsync();

        Assert.False(File.Exists(StartFile));
        Assert.Single(Files("archive"));
        Assert.Equal(1, await MeasurementCountAsync());
    }

    [Fact]
    public async Task ArchiveDisabled_DeletesProcessedInboxCopy_OnlyAfterStorage()
    {
        WriteCalypsoFile(EndFile, "10:33:41");
        using var monitor = Monitor(Options(archive: false));
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("archive"));
        Assert.True(File.Exists(EndFile));
        Assert.Equal(1, await MeasurementCountAsync());
    }

    [Fact]
    public async Task EndFileOlderThanStartFile_IsProcessedFirst()
    {
        // PART-A ZARAS (10:15) és PART-B START (10:16) ugyanabban a körben → az időrend számít.
        WriteCalypsoFile(StartFile, "10:00:00", dmc: "PART-A");
        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        WriteCalypsoFile(EndFile, "10:15:00", dmc: "PART-A");
        WriteCalypsoFile(StartFile, "10:16:00", dmc: "PART-B");
        await monitor.ScanOnceAsync();

        var partA = (await Database.OpenSession().GetAllAsync()).Single(m => m.DmcId == "PART-A");
        Assert.Equal(TimeSpan.FromMinutes(15), partA.ActualCycleTime);
        Assert.Equal(ZeissMeasurementTracking.Domain.Enums.MeasurementIssues.None, partA.Issues);   // nem lett tévesen EndMissing
    }
}
