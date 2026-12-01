using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.UseCases.Measurements;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Infrastructure.Tests.ApplicationTests;

/// <summary>
/// Integrációs tesztek: valódi szolgáltatás + valódi JSON-tároló egy ideiglenes mappában.
/// A Service() minden hívásnál új JsonFileDatabase-t nyit a fájlból → valóban a tárolt adatot olvassuk.
/// </summary>
public sealed class MeasurementServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0);
    private readonly string _directory = Directory.CreateTempSubdirectory("measurement-service").FullName;

    private MeasurementService Service() =>
        new(new JsonFileDatabase(new JsonStoreOptions { FilePath = Path.Combine(_directory, "data.json") }).OpenSession(),
            new FixedTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero)));

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Create_PersistsMeasurement_AndAllowsMultipleMeasurementsPerDmc()
    {
        var service = Service();
        await service.CreateAsync(new CreateMeasurementRequest("DMC-1", "192161", 1, StartedAt: Now.AddHours(-2)));
        await service.CreateAsync(new CreateMeasurementRequest("DMC-1", "192162", 1, StartedAt: Now.AddHours(-1)));   // ugyanaz a munkamenet menti másodszor is

        var results = await Service().GetByDmcIdAsync("DMC-1");
        Assert.Equal(2, results.Count);
        Assert.Equal(["UID-0001", "UID-0002"], results.Select(r => r.UniqueId));
    }

    [Fact]
    public async Task RecordTimestamp_UpdatesStoredMeasurement()
    {
        var service = Service();
        var id = (await service.CreateAsync(new CreateMeasurementRequest("DMC-2", "M1", 2, StartedAt: Now.AddMinutes(-30)))).Id;
        await service.RecordTimestampAsync(id, TimestampType.Finished, Now.AddMinutes(-10));

        var stored = await Service().GetByIdAsync(id);
        Assert.Equal(TimeSpan.FromMinutes(20), stored!.Durations.MeasurementCycle);
    }

    [Fact]
    public async Task RecordTimestamp_RejectsFutureTimestamp()
    {
        var service = Service();
        var created = await service.CreateAsync(new CreateMeasurementRequest("DMC-3", "M1", 3));

        await Assert.ThrowsAsync<InvalidMeasurementDataException>(() =>
            service.RecordTimestampAsync(created.Id, TimestampType.Started, Now.AddYears(36)));
    }

    [Fact]
    public async Task LeadTimeSummary_IgnoresMeasurementsWithMissingTimestamps()
    {
        var service = Service();
        var start = Now.AddHours(-3);
        await service.CreateAsync(new CreateMeasurementRequest("A", "M1", 1,
            start, start.AddMinutes(10), start.AddMinutes(20), start.AddMinutes(40), start.AddMinutes(50)));
        await service.CreateAsync(new CreateMeasurementRequest("B", "M1", 1,
            StartedAt: start, ConfirmedAt: start.AddMinutes(90)));   // T4 hiányzik

        var summary = await Service().GetLeadTimeSummaryAsync();
        var cycle = summary.Segments.Single(s => s.Segment.Code == "T3–T4");

        Assert.Equal(1, cycle.SampleCount);
        Assert.Equal(TimeSpan.FromMinutes(20), cycle.Average);
        Assert.Equal(1, summary.CompleteMeasurementCount);
        Assert.Equal(20.0 / 50.0, summary.MeasurementShareOfLeadTime!.Value, precision: 6);
    }
}
