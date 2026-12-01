using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Infrastructure.Calypso;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

/// <summary>
/// A fájlfigyelő integrációs tesztjei valódi ideiglenes mappákkal és JSON-tárolóval, a megerősített
/// formátummal ({DMC}start.txt / {DMC}end.txt, tartalom: idő + gépszám szóközökkel).
/// A ScanOnceAsync egy ellenőrzési kört futtat, így a tesztek determinisztikusak (nincs időzítőfüggés).
/// </summary>
public sealed class CalypsoFileMonitorTests : IDisposable
{
    private const string Dmc = "12345600000000000000z01012600000001";
    private readonly string _root = Directory.CreateTempSubdirectory("calypso-monitor-test").FullName;
    private readonly ListLogger _logger = new();

    private string ExportDir => Path.Combine(_root, "export");
    private string WorkDir => Path.Combine(_root, "work");
    private JsonFileDatabase Database => new(new JsonStoreOptions { FilePath = Path.Combine(_root, "data.json") });

    public CalypsoFileMonitorTests() => Directory.CreateDirectory(ExportDir);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CalypsoMonitorOptions Options(SourceFileHandling handling = SourceFileHandling.KeepSource,
        bool allowRemoval = false, bool archive = true, TimeSpan? grace = null, TimeSpan? maxAge = null) => new()
    {
        WatchDirectory = ExportDir,
        WorkDirectory = WorkDir,
        SourceFileHandling = handling,
        AllowSourceFileRemoval = allowRemoval,
        ArchiveProcessedFiles = archive,
        StabilityDelay = TimeSpan.Zero,
        RetryDelay = TimeSpan.Zero,
        IncompleteContentGracePeriod = grace ?? TimeSpan.FromSeconds(10),
        MaxFileAge = maxAge ?? TimeSpan.Zero        // a tesztadatok "régiek" (2026.11.11), ezért alapból nincs korlát
    };

    private CalypsoFileMonitor Monitor(CalypsoMonitorOptions options, IngestSnapshotAsync? ingest = null) =>
        new(options, ingest ?? JsonIngest, _logger);

    private Task<IngestionResult> JsonIngest(CalypsoFileSnapshot snapshot, CancellationToken ct)
    {
        var session = Database.OpenSession();
        return new CalypsoEventIngestionService(session, session, session, new CalypsoIngestionOptions(), TimeProvider.System)
            .IngestAsync(snapshot, ct);
    }

    /// <summary>Eseményfájl írása úgy, ahogy a CALYPSO teszi; a módosítási idő a sorban lévő időhöz igazítva (múltbeli).</summary>
    private string Write(MeasurementEventType type, string time, string dmc = Dmc, string machine = "192161", string? rawContent = null)
    {
        var path = Path.Combine(ExportDir, new CalypsoMonitorOptions().FileNameFor(type, dmc));
        File.WriteAllText(path, rawContent ?? time.PadRight(24) + machine.PadRight(25) + "\r\n");
        File.SetLastWriteTime(path, new DateTime(2026, 11, 11) + TimeOnly.ParseExact(time, "HH:mm:ss").ToTimeSpan());
        return path;
    }

    private string[] Files(string sub) =>
        Directory.Exists(Path.Combine(WorkDir, sub))
            ? Directory.GetFiles(Path.Combine(WorkDir, sub), "*.txt", SearchOption.AllDirectories)
            : [];

    private async Task<IReadOnlyList<Domain.Entities.Measurement>> MeasurementsAsync() => await Database.OpenSession().GetAllAsync();

    [Fact]
    public async Task StartAndEndFiles_FormOneCycle_SourceUntouched()
    {
        var start = Write(MeasurementEventType.Start, "14:33:51");
        Write(MeasurementEventType.End, "14:39:51");
        var original = File.ReadAllBytes(start);

        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        var m = Assert.Single(await MeasurementsAsync());
        Assert.Equal(Dmc, m.DmcId);
        Assert.Equal("192161", m.MachineId);
        Assert.Equal(TimeSpan.FromMinutes(6), m.ActualCycleTime);
        Assert.Equal(original, File.ReadAllBytes(start));      // a forrás érintetlen
        Assert.Equal(2, Files("archive").Length);
        Assert.Empty(Files("inbox"));
    }

    [Fact]
    public async Task ManyDmcsInOneFolder_AllProcessed()
    {
        for (var i = 0; i < 20; i++)
        {
            var dmc = $"99001000010000000000z26120100{i:D6}";
            Write(MeasurementEventType.Start, $"10:{i:D2}:00", dmc, machine: $"19216{i % 6}");
            Write(MeasurementEventType.End, $"10:{i:D2}:30", dmc, machine: $"19216{i % 6}");
        }

        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        var all = await MeasurementsAsync();
        Assert.Equal(20, all.Count);
        Assert.All(all, m => Assert.Equal(TimeSpan.FromSeconds(30), m.ActualCycleTime));
    }

    [Fact]
    public async Task Restart_WithUnchangedFiles_CapturesNothingAgain()
    {
        Write(MeasurementEventType.Start, "14:33:51");
        Write(MeasurementEventType.End, "14:39:51");

        using (var first = Monitor(Options())) await first.ScanOnceAsync();
        using (var afterRestart = Monitor(Options()))
        {
            await afterRestart.ScanOnceAsync();
            await afterRestart.ScanOnceAsync();
        }

        Assert.Single(await MeasurementsAsync());
        Assert.Equal(2, Files("archive").Length);            // nem lett újabb másolat
        Assert.True(File.Exists(Path.Combine(WorkDir, "captured.log")));
    }

    [Fact]
    public async Task SameDmcMeasuredAgain_FilesOverwritten_NewCycleRecorded()
    {
        using var monitor = Monitor(Options());
        Write(MeasurementEventType.Start, "10:00:00");
        Write(MeasurementEventType.End, "10:06:00");
        await monitor.ScanOnceAsync();

        Write(MeasurementEventType.Start, "11:00:00");     // újramérés: ugyanazok a fájlnevek, új tartalom
        Write(MeasurementEventType.End, "11:07:00");
        await monitor.ScanOnceAsync();

        var cycles = (await MeasurementsAsync()).Select(m => m.ActualCycleTime).ToList();
        Assert.Equal([TimeSpan.FromMinutes(6), TimeSpan.FromMinutes(7)], cycles);
    }

    [Fact]
    public async Task FilesOlderThanMaxFileAge_AreSkipped()
    {
        Write(MeasurementEventType.Start, "10:00:00");      // 2026.11.11 – régebbi az 1 napnál
        using var monitor = Monitor(Options(maxAge: TimeSpan.FromDays(1)));
        await monitor.ScanOnceAsync();

        Assert.Empty(await MeasurementsAsync());
        Assert.Empty(Files("inbox"));
    }

    [Fact]
    public async Task OtherFilesInFolder_AreIgnored()
    {
        File.WriteAllText(Path.Combine(ExportDir, "notes.txt"), "valami");
        File.WriteAllText(Path.Combine(ExportDir, Dmc + "start.csv"), "valami");
        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("errors"));
    }

    [Fact]
    public async Task StorageFailure_KeepsFilesInInbox_AndCaptureContinues_ThenRetrySucceeds()
    {
        var storageUp = false;
        Task<IngestionResult> FlakyIngest(CalypsoFileSnapshot s, CancellationToken ct) =>
            storageUp ? JsonIngest(s, ct) : throw new IOException("adatbázis nem elérhető");

        using var monitor = Monitor(Options(), FlakyIngest);

        Write(MeasurementEventType.Start, "10:00:00", dmc: "PART-A");
        await monitor.ScanOnceAsync();
        Write(MeasurementEventType.Start, "10:20:00", dmc: "PART-B");
        await monitor.ScanOnceAsync();

        Assert.Equal(2, Files("inbox").Length);
        Assert.Empty(Files("archive"));
        Assert.Empty(await MeasurementsAsync());

        storageUp = true;
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Equal(2, Files("archive").Length);
        Assert.Equal(2, (await MeasurementsAsync()).Count);
    }

    [Fact]
    public async Task IncompleteContent_IsNotCapturedDuringGracePeriod()
    {
        var path = Path.Combine(ExportDir, Dmc + "start.txt");
        File.WriteAllText(path, "14:3");                  // félig kiírt sor, épp most
        using var monitor = Monitor(Options(grace: TimeSpan.FromMinutes(5)));
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("errors"));

        File.WriteAllText(path, "14:33:51                192161   \r\n");   // az írás befejeződött
        await monitor.ScanOnceAsync();
        Assert.Single(await MeasurementsAsync());
    }

    [Fact]
    public async Task InvalidContent_AfterGracePeriod_GoesToErrors_AndIsNotRetriedForever()
    {
        var path = Write(MeasurementEventType.Start, "10:00:00", rawContent: "valami teljesen más formátum");
        using var monitor = Monitor(Options(grace: TimeSpan.Zero));
        await monitor.ScanOnceAsync();
        await monitor.ScanOnceAsync();

        Assert.Single(Files("errors"));
        Assert.Empty(await MeasurementsAsync());
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task EmptyFile_IsIgnored()
    {
        var path = Path.Combine(ExportDir, Dmc + "start.txt");
        File.WriteAllText(path, "");
        File.SetLastWriteTime(path, DateTime.Now.AddMinutes(-1));
        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("errors"));
    }

    [Fact]
    public async Task MoveSource_WithoutExplicitPermission_DoesNotTouchSource()
    {
        var path = Write(MeasurementEventType.Start, "14:33:51");
        using var monitor = Monitor(Options(SourceFileHandling.MoveSource, allowRemoval: false));
        await monitor.ScanOnceAsync();

        Assert.True(File.Exists(path));
        Assert.Single(await MeasurementsAsync());
        Assert.Contains(_logger.Entries, e => e.Message.Contains("AllowSourceFileRemoval = false"));
    }

    [Fact]
    public async Task MoveSource_WithPermission_RemovesSource_AfterSafeCapture()
    {
        var path = Write(MeasurementEventType.Start, "14:33:51");
        using var monitor = Monitor(Options(SourceFileHandling.MoveSource, allowRemoval: true));
        await monitor.ScanOnceAsync();

        Assert.False(File.Exists(path));
        Assert.Single(Files("archive"));
        Assert.Equal(Dmc, Assert.Single(await MeasurementsAsync()).DmcId);   // a DMC az áthelyezett fájl nevéből jön
    }

    [Fact]
    public async Task ArchiveDisabled_DeletesProcessedInboxCopy_OnlyAfterStorage()
    {
        var path = Write(MeasurementEventType.End, "14:39:51");
        using var monitor = Monitor(Options(archive: false));
        await monitor.ScanOnceAsync();

        Assert.Empty(Files("inbox"));
        Assert.Empty(Files("archive"));
        Assert.True(File.Exists(path));
        Assert.Single(await MeasurementsAsync());
    }

    [Fact]
    public async Task OlderEndIsProcessedBeforeNewerStart_OnSameMachine()
    {
        // PART-A vége (10:15) és PART-B kezdete (10:16) ugyanabban a körben → az időrend számít.
        Write(MeasurementEventType.Start, "10:00:00", dmc: "PART-A");
        using var monitor = Monitor(Options());
        await monitor.ScanOnceAsync();

        Write(MeasurementEventType.Start, "10:16:00", dmc: "PART-B");
        Write(MeasurementEventType.End, "10:15:00", dmc: "PART-A");
        await monitor.ScanOnceAsync();

        var partA = (await MeasurementsAsync()).Single(m => m.DmcId == "PART-A");
        Assert.Equal(TimeSpan.FromMinutes(15), partA.ActualCycleTime);
        Assert.Equal(MeasurementIssues.None, partA.Issues);    // nem lett tévesen EndMissing
    }

    [Fact]
    public async Task LegacyFixedFileMode_StillWorks()
    {
        var legacy = new CalypsoMonitorOptions
        {
            WatchDirectory = ExportDir, WorkDirectory = WorkDir, StabilityDelay = TimeSpan.Zero, MaxFileAge = TimeSpan.Zero,
            DmcInFileName = false, StartFileSuffix = "START.txt", EndFileSuffix = "ZARAS.txt",
            Format = new CalypsoLineFormatOptions { Delimiter = "\t", DmcFieldIndex = 0, TimeFieldIndex = 1, MachineFieldIndex = 2, ExpectedFieldCount = 3 }
        };
        File.WriteAllText(Path.Combine(ExportDir, "START.txt"), $"{Dmc}\t10:00:00\t192161\r\n");
        File.SetLastWriteTime(Path.Combine(ExportDir, "START.txt"), new DateTime(2026, 11, 11, 10, 0, 0));

        using var monitor = Monitor(legacy);
        await monitor.ScanOnceAsync();
        Assert.Equal(Dmc, Assert.Single(await MeasurementsAsync()).DmcId);
    }
}
