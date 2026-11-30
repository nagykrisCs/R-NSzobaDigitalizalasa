using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Persistence;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Persistence.Repositories;
using ZeissMeasurementTracking.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Tests.Calypso;

/// <summary>
/// Ugyanazok a forgatókönyvek MINDKÉT tárolóval (SQLite/EF Core és JSON-fájl) lefutnak:
/// az absztrakt ősosztály tartalmazza a teszteket, a leszármazottak csak a tárolót adják (polimorfizmus).
/// Minden OpenService() hívás új munkamenet – ez szimulálja az újraindítást / új DI-scope-ot.
/// </summary>
public abstract class IngestionScenarioTests : IDisposable
{
    protected const string Dmc = "12345600000000000000z01012600000001";
    private static readonly DateTime Day = new(2026, 11, 11);

    protected static readonly CalypsoIngestionOptions Options = new();

    protected abstract ICalypsoEventIngestionService OpenService();
    protected abstract Task<IReadOnlyList<Measurement>> LoadMeasurementsAsync();
    public abstract void Dispose();

    protected static CalypsoFileSnapshot Snapshot(MeasurementEventType type, string time, string machine = "192161", string dmc = Dmc, DateTime? fileWrite = null)
    {
        var t = TimeOnly.ParseExact(time, "HH:mm:ss");
        var line = $"{dmc}\t{time}\t{machine}";
        return new CalypsoFileSnapshot(type, type == MeasurementEventType.Start ? "START.txt" : "ZARAS.txt",
            fileWrite ?? Day + t.ToTimeSpan(), DateTime.Now, [new CalypsoEventRecord(dmc, t, machine, line, 1)]);
    }

    private async Task<EventIngestionOutcome> IngestAsync(CalypsoFileSnapshot snapshot) =>
        Assert.Single((await OpenService().IngestAsync(snapshot)).Outcomes);

    [Fact]
    public async Task StartThenEnd_InSeparateSessions_FormOneCycle()
    {
        var start = await IngestAsync(Snapshot(MeasurementEventType.Start, "10:18:41"));
        var end = await IngestAsync(Snapshot(MeasurementEventType.End, "10:33:41"));

        Assert.Equal(EventMatchOutcome.NewMeasurementStarted, start.Outcome);
        Assert.Equal(EventMatchOutcome.EndMatchedToStart, end.Outcome);
        Assert.Equal(start.MeasurementId, end.MeasurementId);
        Assert.Equal(TimeSpan.FromMinutes(15), end.ActualCycleTime);

        var m = Assert.Single(await LoadMeasurementsAsync());
        Assert.Equal(new DateTime(2026, 11, 11, 10, 33, 41), m.FinishedAt);
        Assert.Null(m.Priority);
    }

    [Fact]
    public async Task SameSnapshotAgain_AfterRestart_IsDuplicate()
    {
        await IngestAsync(Snapshot(MeasurementEventType.Start, "10:18:41"));
        var again = await IngestAsync(Snapshot(MeasurementEventType.Start, "10:18:41"));

        Assert.Equal(EventMatchOutcome.Duplicate, again.Outcome);
        Assert.Single(await LoadMeasurementsAsync());
    }

    [Fact]
    public async Task SameLineRewrittenMuchLater_IsDuplicate_NotANewDayEvent()
    {
        await IngestAsync(Snapshot(MeasurementEventType.Start, "10:18:41"));
        // A fájlt 14 órával később újra kiírták változatlan tartalommal → a dátum másnapra csúszna.
        var touched = await IngestAsync(Snapshot(MeasurementEventType.Start, "10:18:41", fileWrite: Day.AddHours(24 + 0.5)));

        Assert.Equal(EventMatchOutcome.Duplicate, touched.Outcome);
        Assert.Single(await LoadMeasurementsAsync());
    }

    [Fact]
    public async Task NewStartOnSameMachine_FlagsOpenMeasurementAsEndMissing_UntilEndArrives()
    {
        await IngestAsync(Snapshot(MeasurementEventType.Start, "10:00:00", dmc: "PART-A"));
        await IngestAsync(Snapshot(MeasurementEventType.Start, "10:20:00", dmc: "PART-B"));

        var partA = (await LoadMeasurementsAsync()).Single(m => m.DmcId == "PART-A");
        Assert.True(partA.HasIssue(MeasurementIssues.EndMissing));

        // A ZARAS késve, de megérkezik → a jelzés megszűnik.
        await IngestAsync(Snapshot(MeasurementEventType.End, "10:15:00", dmc: "PART-A"));
        partA = (await LoadMeasurementsAsync()).Single(m => m.DmcId == "PART-A");
        Assert.False(partA.HasIssue(MeasurementIssues.EndMissing));
        Assert.Equal(TimeSpan.FromMinutes(15), partA.ActualCycleTime);
    }

    [Fact]
    public async Task MidnightCycle_GetsCorrectDates()
    {
        await IngestAsync(Snapshot(MeasurementEventType.Start, "23:55:00", fileWrite: new DateTime(2026, 11, 11, 23, 55, 1)));
        var end = await IngestAsync(Snapshot(MeasurementEventType.End, "00:07:30", fileWrite: new DateTime(2026, 11, 12, 0, 7, 31)));

        Assert.Equal(TimeSpan.FromSeconds(750), end.ActualCycleTime);
        Assert.Equal(new DateTime(2026, 11, 12, 0, 7, 30), end.EventTime);
    }

    [Fact]
    public async Task RejectedEvent_IsStoredInEventLog_AndNotRetriedForever()
    {
        // Egy kézzel rögzített mérésnél T5 = 10:05, ezért egy 10:20-as END sorrendhibát okozna.
        await IngestAsync(Snapshot(MeasurementEventType.Start, "10:00:00"));
        await SetConfirmedAsync(new DateTime(2026, 11, 11, 10, 5, 0));

        var end = await IngestAsync(Snapshot(MeasurementEventType.End, "10:20:00"));
        Assert.Equal(EventMatchOutcome.Rejected, end.Outcome);

        var again = await IngestAsync(Snapshot(MeasurementEventType.End, "10:20:00"));
        Assert.Equal(EventMatchOutcome.Duplicate, again.Outcome);

        var events = await OpenService().GetRecentEventsAsync(10);
        Assert.Contains(events, e => e.Outcome == EventMatchOutcome.Rejected && e.Note!.Contains("nem lehet későbbi"));
    }

    protected abstract Task SetConfirmedAsync(DateTime confirmedAt);
}

public sealed class SqliteIngestionScenarioTests : IngestionScenarioTests
{
    private readonly SqliteTestDatabase _db = new();
    private readonly List<IDisposable> _contexts = [];

    protected override ICalypsoEventIngestionService OpenService()
    {
        var context = _db.CreateContext();
        _contexts.Add(context);
        return new CalypsoEventIngestionService(new MeasurementRepository(context), new MeasurementEventRepository(context),
            new EfUnitOfWork(context), Options, TimeProvider.System);
    }

    protected override async Task<IReadOnlyList<Measurement>> LoadMeasurementsAsync()
    {
        using var context = _db.CreateContext();
        return await new MeasurementRepository(context).GetAllAsync();
    }

    protected override async Task SetConfirmedAsync(DateTime confirmedAt)
    {
        using var context = _db.CreateContext();
        var repo = new MeasurementRepository(context);
        (await repo.GetAllAsync()).Single().RecordTimestamp(TimestampType.Confirmed, confirmedAt);
        await repo.SaveChangesAsync();
    }

    public override void Dispose()
    {
        _contexts.ForEach(c => c.Dispose());
        _db.Dispose();
    }
}

public sealed class JsonStoreIngestionScenarioTests : IngestionScenarioTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("json-store-test").FullName;
    private JsonStoreOptions StoreOptions => new() { FilePath = Path.Combine(_directory, "measurements.json") };

    /// <summary>Minden alkalommal új JsonFileDatabase példány a fájlból → valódi "újraindítás".</summary>
    protected override ICalypsoEventIngestionService OpenService()
    {
        var session = new JsonFileDatabase(StoreOptions).OpenSession();
        return new CalypsoEventIngestionService(session, session, session, Options, TimeProvider.System);
    }

    protected override Task<IReadOnlyList<Measurement>> LoadMeasurementsAsync() =>
        new JsonFileDatabase(StoreOptions).OpenSession().GetAllAsync();

    protected override async Task SetConfirmedAsync(DateTime confirmedAt)
    {
        var session = new JsonFileDatabase(StoreOptions).OpenSession();
        (await session.GetAllAsync()).Single().RecordTimestamp(TimestampType.Confirmed, confirmedAt);
        await session.SaveChangesAsync();
    }

    public override void Dispose() => Directory.Delete(_directory, recursive: true);
}
