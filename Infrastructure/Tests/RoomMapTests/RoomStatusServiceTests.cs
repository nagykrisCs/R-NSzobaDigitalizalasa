using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.RoomMap;
using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Infrastructure.Tests.RoomMapTests;

/// <summary>A térkép állapotlogikája JSON-tárolóval és "megállított órával".</summary>
public sealed class RoomStatusServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 1, 10, 0, 0);
    private readonly string _dir = Directory.CreateTempSubdirectory("room-status").FullName;
    private JsonFileDatabase Db => new(new JsonStoreOptions { FilePath = Path.Combine(_dir, "data.json") });

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FixedSamples(params CycleTimeSample[] samples) : ICycleTimeSampleSource
    {
        public string Name => "Ciklusidő-adatbázis";
        public int Priority => 10;
        public Task<IReadOnlyList<CycleTimeSample>> GetSamplesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CycleTimeSample>>(samples);
    }

    private async Task AddAsync(string dmc, string machine, DateTime start, DateTime? end = null)
    {
        var session = Db.OpenSession();
        var m = new Measurement(dmc, machine);
        m.RecordTimestamp(TimestampType.Started, start);
        if (end is { } e) m.RecordTimestamp(TimestampType.Finished, e);
        await session.AddAsync(m);
        await session.SaveChangesAsync();
    }

    private async Task<RoomSnapshot> SnapshotAsync(params MachineLayout[] machines)
    {
        var session = Db.OpenSession();
        var time = new FixedTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero));
        var estimation = new EstimationOptions();
        var sources = new ICycleTimeSampleSource[]
        {
            new FixedSamples(Enumerable.Repeat(new CycleTimeSample("9900100001", "M1", TimeSpan.FromMinutes(20)), 5).ToArray())
        };
        return await new RoomStatusService(session, sources, new PartKeyResolver(estimation), estimation,
            new RoomLayoutOptions { Machines = [.. machines] }, new CalypsoIngestionOptions(), time).GetSnapshotAsync();
    }

    private static MachineLayout Layout(string id, int column) => new() { MachineId = id, Name = $"Gép {id}", Column = column, Row = 1 };

    [Fact]
    public async Task OpenMeasurement_ShowsRemainingTime()
    {
        await AddAsync("99001000010000000000z261201000001", "M1", Now.AddMinutes(-5));

        var machine = Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines);
        Assert.Equal(MachineState.Measuring, machine.State);
        Assert.Equal("9900100001", machine.Current!.PartKey);
        Assert.Equal(15 * 60, machine.Current.RemainingSeconds);
        Assert.Equal(Now.AddMinutes(15), machine.Current.ExpectedFinishAt);
        Assert.Equal(0.25, machine.Current.Progress);
    }

    [Fact]
    public async Task ElapsedBeyondTolerance_IsOverdue()
    {
        await AddAsync("99001000010000000000z261201000001", "M1", Now.AddMinutes(-24));   // 20 perc + 15% = 23 perc
        var machine = Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines);
        Assert.Equal(MachineState.Overdue, machine.State);
        Assert.True(machine.Current!.RemainingSeconds < 0);
    }

    [Fact]
    public async Task NoEstimate_StillShowsElapsedTime()
    {
        await AddAsync("UNKNOWN-PART", "M1", Now.AddMinutes(-3));
        var machine = Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines);
        Assert.Equal(MachineState.Measuring, machine.State);
        Assert.Null(machine.Current!.Estimate);
        Assert.Equal(180, machine.Current.ElapsedSeconds);
    }

    [Fact]
    public async Task FinishedMeasurement_MachineIsIdle_WithLastMeasurement()
    {
        await AddAsync("PART-A", "M1", Now.AddMinutes(-30), Now.AddMinutes(-10));
        var machine = Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines);
        Assert.Equal(MachineState.Idle, machine.State);
        Assert.Equal(20 * 60, machine.Last!.CycleSeconds);
    }

    [Fact]
    public async Task LostZaras_NewerStartReplacesOldOne()
    {
        await AddAsync("PART-A", "M1", Now.AddMinutes(-40));             // ZARAS elveszett
        await AddAsync("PART-B", "M1", Now.AddMinutes(-2));
        var machine = Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines);
        Assert.Equal("PART-B", machine.Current!.DmcId);
    }

    [Fact]
    public async Task VeryOldOpenMeasurement_IsUnknown()
    {
        await AddAsync("PART-A", "M1", Now.AddHours(-13));               // MaxCycleDuration = 12 óra
        Assert.Equal(MachineState.Unknown, Assert.Single((await SnapshotAsync(Layout("M1", 1))).Machines).State);
    }

    [Fact]
    public async Task NewPart_LearnsFromOwnHistory_IgnoringUnreliableMeasurements()
    {
        // 3 lezárt saját mérés (10, 12, 14 perc) + egy megbízhatatlan (START nélküli ZARAS-ból párosított, jelölt)
        for (var i = 0; i < 3; i++)
            await AddAsync($"7700000001-{i}", "M1", Now.AddHours(-5 + i), Now.AddHours(-5 + i).AddMinutes(10 + 2 * i));
        var session = Db.OpenSession();
        var flagged = new Measurement("7700000001-x", "M1");
        flagged.RecordTimestamp(TimestampType.Started, Now.AddHours(-1));
        flagged.RecordTimestamp(TimestampType.Finished, Now.AddHours(-1).AddMinutes(50));
        flagged.FlagIssue(MeasurementIssues.ConflictingEvents);
        await session.AddAsync(flagged);
        await session.SaveChangesAsync();

        await AddAsync("7700000001-now", "M1", Now.AddMinutes(-4));      // most mérődik

        var reading = Db.OpenSession();
        var time = new FixedTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero));
        var estimation = new EstimationOptions { PartKeyPattern = @"^(?<part>\d{10})" };
        var resolver = new PartKeyResolver(estimation);
        var history = new HistoryCycleTimeSource(reading, resolver, estimation, new CalypsoIngestionOptions(), time);
        var snapshot = await new RoomStatusService(reading, [history], resolver, estimation,
            new RoomLayoutOptions { Machines = [Layout("M1", 1)] }, new CalypsoIngestionOptions(), time).GetSnapshotAsync();

        var estimate = Assert.Single(snapshot.Machines).Current!.Estimate!;
        Assert.Equal("Saját előzmények", estimate.SourceName);
        Assert.Equal(3, estimate.SampleCount);                 // a jelölt mérés nem számít
        Assert.Equal(12 * 60, estimate.ExpectedSeconds);
    }

    [Fact]
    public async Task UnconfiguredMachineFromData_IsAppended()
    {
        await AddAsync("PART-A", "M9", Now.AddMinutes(-1));
        var snapshot = await SnapshotAsync(Layout("M1", 1));

        Assert.Equal(["M1", "M9"], snapshot.Machines.Select(m => m.MachineId));
        Assert.False(snapshot.Machines[1].IsConfigured);
        Assert.Equal(MachineState.Idle, snapshot.Machines[0].State);
    }
}
