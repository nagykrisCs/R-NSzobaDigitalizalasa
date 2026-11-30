using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Infrastructure.Import;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Persistence.Repositories;
using ZeissMeasurementTracking.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Tests.Application;

/// <summary>Integrációs tesztek: valódi szolgáltatás + valódi repository + memóriabeli SQLite.</summary>
public sealed class MeasurementServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0);
    private readonly SqliteTestDatabase _db = new();

    private MeasurementService CreateService(MeasurementDbContext context) =>
        new(new MeasurementRepository(context),
            [new DelimitedTextMeasurementImporter()],
            new FixedTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero)));

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_PersistsMeasurement_AndAllowsMultipleMeasurementsPerDmc()
    {
        using (var context = _db.CreateContext())
        {
            var service = CreateService(context);
            await service.CreateAsync(new CreateMeasurementRequest("DMC-1", "192161", 1, StartedAt: Now.AddHours(-2)));
            await service.CreateAsync(new CreateMeasurementRequest("DMC-1", "192162", 1, StartedAt: Now.AddHours(-1)));
        }

        using (var context = _db.CreateContext())   // új kontextus: tényleg az adatbázisból olvasunk
        {
            var results = await CreateService(context).GetByDmcIdAsync("DMC-1");
            Assert.Equal(2, results.Count);
            Assert.Equal(["UID-0001", "UID-0002"], results.Select(r => r.UniqueId));
        }
    }

    [Fact]
    public async Task RecordTimestamp_UpdatesStoredMeasurement()
    {
        int id;
        using (var context = _db.CreateContext())
        {
            var service = CreateService(context);
            id = (await service.CreateAsync(new CreateMeasurementRequest("DMC-2", "M1", 2, StartedAt: Now.AddMinutes(-30)))).Id;
            await service.RecordTimestampAsync(id, TimestampType.Finished, Now.AddMinutes(-10));
        }

        using (var context = _db.CreateContext())
        {
            var stored = await CreateService(context).GetByIdAsync(id);
            Assert.Equal(TimeSpan.FromMinutes(20), stored!.Durations.MeasurementCycle);
        }
    }

    [Fact]
    public async Task RecordTimestamp_RejectsFutureTimestamp()
    {
        using var context = _db.CreateContext();
        var service = CreateService(context);
        var created = await service.CreateAsync(new CreateMeasurementRequest("DMC-3", "M1", 3));

        await Assert.ThrowsAsync<InvalidMeasurementDataException>(() =>
            service.RecordTimestampAsync(created.Id, TimestampType.Started, Now.AddYears(36)));
    }

    [Fact]
    public async Task Import_SavesValidRows_AndReportsInvalidRowsWithLineNumbers()
    {
        var file = Path.Combine(Path.GetTempPath(), $"import-test-{Guid.NewGuid():N}.csv");
        await File.WriteAllLinesAsync(file,
        [
            "DmcId;MachineId;Priority;RegisteredAt;ArrivedAt;StartedAt;FinishedAt;ConfirmedAt",
            "OK-1;M1;1;2026.11.12 06:00:00;;2026.11.12 06:30:00;2026.11.12 06:45:00;",   // 2. sor – jó
            "BAD-ORDER;M1;1;;;2026.11.12 07:00:00;2026.11.12 06:00:00;",                 // 3. sor – rossz sorrend
            "BAD-DATE;M1;1;2026.99.12 06:00:00;;;;",                                      // 4. sor – rossz dátum
        ]);

        try
        {
            using var context = _db.CreateContext();
            var summary = await CreateService(context).ImportFromFileAsync(file);

            Assert.Equal(1, summary.ImportedCount);
            Assert.Equal([3, 4], summary.Errors.Select(e => e.SourceLine));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Import_ThrowsForUnsupportedFileType()
    {
        using var context = _db.CreateContext();
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            CreateService(context).ImportFromFileAsync("adatok.xlsx"));
    }

    [Fact]
    public async Task LeadTimeSummary_IgnoresMeasurementsWithMissingTimestamps()
    {
        using var context = _db.CreateContext();
        var service = CreateService(context);
        var start = Now.AddHours(-3);
        await service.CreateAsync(new CreateMeasurementRequest("A", "M1", 1,
            start, start.AddMinutes(10), start.AddMinutes(20), start.AddMinutes(40), start.AddMinutes(50)));
        await service.CreateAsync(new CreateMeasurementRequest("B", "M1", 1,
            StartedAt: start, ConfirmedAt: start.AddMinutes(90)));   // T4 hiányzik

        var summary = await service.GetLeadTimeSummaryAsync();
        var cycle = summary.Segments.Single(s => s.Segment.Code == "T3–T4");

        Assert.Equal(1, cycle.SampleCount);
        Assert.Equal(TimeSpan.FromMinutes(20), cycle.Average);
        Assert.Equal(1, summary.CompleteMeasurementCount);
        Assert.Equal(20.0 / 50.0, summary.MeasurementShareOfLeadTime!.Value, precision: 6);
    }

    [Fact]
    public async Task SampleData_LoadsAndPassesDomainValidation()
    {
        using var context = _db.CreateContext();
        var count = await new SampleDataService(new MeasurementRepository(context)).LoadSampleDataAsync();
        var all = await CreateService(context).GetAllAsync();
        Assert.Equal(count, all.Count);
    }
}
