using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.RoomMap;
using ZeissMeasurementTracking.Domain.ValueObjects;
using ZeissMeasurementTracking.Infrastructure.Estimation;
using ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

namespace ZeissMeasurementTracking.Infrastructure.Tests.RoomMapTests;

public class CycleTimeStatisticsTests
{
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void Expected_IsAverage_WithoutOutliers()
    {
        // 10, 11, 12 perc + egy elfelejtett ZARAS (60 perc) + egy megszakított mérés (1 perc)
        var stats = CycleTimeStatistics.From([Min(10), Min(11), Min(12), Min(60), Min(1)])!;

        Assert.Equal(5, stats.SampleCount);
        Assert.Equal(3, stats.UsedSampleCount);
        Assert.Equal(Min(11), stats.Expected);
        Assert.Equal(Min(11), stats.Median);
    }

    [Fact]
    public void NoPositiveSamples_ReturnsNull() =>
        Assert.Null(CycleTimeStatistics.From([TimeSpan.Zero, Min(-1)]));
}

public class PartKeyResolverTests
{
    [Theory]
    [InlineData("12345600000000000000z01012600000001", "1234560000")]   // első 10 számjegy
    [InlineData("  9900100001XYZ ", "9900100001")]
    [InlineData("ABC-123", "ABC-123")]                                    // nem illeszkedik → teljes DMC
    public void ResolvesPartKey(string dmc, string expected) =>
        Assert.Equal(expected, new PartKeyResolver(new EstimationOptions()).Resolve(dmc));

    [Fact]
    public void PatternWithoutPartGroup_IsRejected() =>
        Assert.Throws<ArgumentException>(() => new PartKeyResolver(new EstimationOptions { PartKeyPattern = @"^\d{10}" }));
}

public class CycleTimeEstimatorTests
{
    private sealed class FakeSource(string name, int priority, params CycleTimeSample[] samples) : ICycleTimeSampleSource
    {
        public string Name => name;
        public int Priority => priority;
        public Task<IReadOnlyList<CycleTimeSample>> GetSamplesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CycleTimeSample>>(samples);
    }

    private static CycleTimeSample[] Samples(string part, string? machine, double minutes, int count) =>
        Enumerable.Range(0, count).Select(_ => new CycleTimeSample(part, machine, TimeSpan.FromMinutes(minutes))).ToArray();

    private static readonly EstimationOptions Options = new() { MinSamples = 3 };

    [Fact]
    public async Task ReferenceDatabase_WinsOverHistory_AtSameSpecificity()
    {
        var estimator = new CycleTimeEstimator(
        [
            new FakeSource("Saját előzmények", 20, Samples("P", "M1", 20, 5)),
            new FakeSource("Ciklusidő-adatbázis", 10, Samples("P", "M1", 15, 50)),
        ], Options);

        var estimate = (await estimator.EstimateAsync("P", "M1"))!;
        Assert.Equal("Ciklusidő-adatbázis", estimate.SourceName);
        Assert.Equal(TimeSpan.FromMinutes(15), estimate.Statistics.Expected);
        Assert.Equal(EstimateBasis.PartOnMachine, estimate.Basis);
    }

    [Fact]
    public async Task MachineSpecificHistory_BeatsGenericReference()
    {
        var estimator = new CycleTimeEstimator(
        [
            new FakeSource("Ciklusidő-adatbázis", 10, Samples("P", "M2", 15, 50)),    // másik gépen
            new FakeSource("Saját előzmények", 20, Samples("P", "M1", 18, 4)),       // ezen a gépen
        ], Options);

        var estimate = (await estimator.EstimateAsync("P", "M1"))!;
        Assert.Equal("Saját előzmények", estimate.SourceName);
        Assert.Equal(EstimateBasis.PartOnMachine, estimate.Basis);
    }

    [Fact]
    public async Task FallsBackToAnyMachine_ThenNull()
    {
        var estimator = new CycleTimeEstimator([new FakeSource("DB", 10, Samples("P", "M2", 15, 5))], Options);

        Assert.Equal(EstimateBasis.PartAnyMachine, (await estimator.EstimateAsync("P", "M1"))!.Basis);
        Assert.Null(await estimator.EstimateAsync("UNKNOWN", "M1"));
    }

    [Fact]
    public async Task TooFewSamples_AreNotUsed()
    {
        var estimator = new CycleTimeEstimator([new FakeSource("DB", 10, Samples("P", "M1", 15, 2))], Options);
        Assert.Null(await estimator.EstimateAsync("P", "M1"));
    }
}

public sealed class CsvCycleTimeReferenceSourceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cycle-csv").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private CsvCycleTimeReferenceSource Source(string content, ReferenceCycleTimeOptions? options = null)
    {
        var path = Path.Combine(_dir, "export.csv");
        File.WriteAllText(path, content);
        var o = options ?? new ReferenceCycleTimeOptions();
        return new CsvCycleTimeReferenceSource(new ReferenceCycleTimeOptions
        {
            FilePath = path, PartColumn = o.PartColumn, PartColumnContainsDmc = o.PartColumnContainsDmc,
            MachineColumn = o.MachineColumn, CycleTimeColumn = o.CycleTimeColumn, CycleTimeUnit = o.CycleTimeUnit,
            StartColumn = o.StartColumn, EndColumn = o.EndColumn
        }, new PartKeyResolver(new EstimationOptions()), new ListLogger());
    }

    [Fact]
    public async Task ReadsSecondsColumn_SkipsBadRows()
    {
        var samples = await Source("PartNumber;MachineId;CycleTimeSeconds\nP1;192161;900\nP1;;600,5\nP2;192161;abc\n;192161;100\n").GetSamplesAsync();

        Assert.Equal(2, samples.Count);
        Assert.Equal(new CycleTimeSample("P1", "192161", TimeSpan.FromSeconds(900)), samples[0]);
        Assert.Null(samples[1].MachineId);
        Assert.Equal(TimeSpan.FromSeconds(600.5), samples[1].CycleTime);
    }

    [Fact]
    public async Task ComputesDurationFromStartEnd_AndResolvesDmcToPartKey()
    {
        var samples = await Source(
            "DMC;Gep;Kezdes;Vege\n12345600000000000000z01012600000001;192161;2026.11.11 23:55:00;2026.11.12 00:07:30\n",
            new ReferenceCycleTimeOptions
            {
                PartColumn = "DMC", PartColumnContainsDmc = true, MachineColumn = "Gep",
                CycleTimeColumn = "nincs", StartColumn = "Kezdes", EndColumn = "Vege"
            }).GetSamplesAsync();

        var sample = Assert.Single(samples);
        Assert.Equal("1234560000", sample.PartKey);
        Assert.Equal(TimeSpan.FromSeconds(750), sample.CycleTime);
    }

    [Fact]
    public async Task MissingFile_ReturnsNoSamples()
    {
        var source = new CsvCycleTimeReferenceSource(new ReferenceCycleTimeOptions { FilePath = Path.Combine(_dir, "nincs.csv") },
            new PartKeyResolver(new EstimationOptions()), new ListLogger());
        Assert.Empty(await source.GetSamplesAsync());
    }
}
