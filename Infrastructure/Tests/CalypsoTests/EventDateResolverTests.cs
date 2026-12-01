using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

public class EventDateResolverTests
{
    private static readonly EventDateResolver Resolver = new(new EventDateResolutionOptions());

    [Fact]
    public void UsesFileWriteDate_WhenTimeMatches()
    {
        var r = Resolver.Resolve(new TimeOnly(10, 33, 41), new DateTime(2026, 11, 11, 10, 33, 42), detectedAt: new DateTime(2026, 11, 30, 8, 0, 0));
        Assert.Equal(new DateTime(2026, 11, 11, 10, 33, 41), r.EventTime);   // NEM a mai (észlelési) dátum
        Assert.False(r.IsUncertain);
    }

    [Fact]
    public void BeforeMidnight_WrittenAfterMidnight_ResolvesToPreviousDay()
    {
        var r = Resolver.Resolve(new TimeOnly(23, 59, 50), new DateTime(2026, 11, 12, 0, 0, 3), DateTime.Now);
        Assert.Equal(new DateTime(2026, 11, 11, 23, 59, 50), r.EventTime);
        Assert.False(r.IsUncertain);
    }

    [Fact]
    public void AfterMidnight_WrittenBeforeMidnight_ResolvesToNextDay()
    {
        // Kis óraeltérés (a fájlidő pár mp-cel korábbi) éjfélkor.
        var r = Resolver.Resolve(new TimeOnly(0, 0, 2), new DateTime(2026, 11, 11, 23, 59, 58), DateTime.Now);
        Assert.Equal(new DateTime(2026, 11, 12, 0, 0, 2), r.EventTime);
    }

    [Fact]
    public void LargeDeviation_IsFlaggedUncertain()
    {
        var r = Resolver.Resolve(new TimeOnly(10, 0, 0), new DateTime(2026, 11, 11, 14, 0, 0), DateTime.Now);
        Assert.True(r.IsUncertain);
        Assert.Equal(TimeSpan.FromHours(-4), r.Deviation);
    }

    [Fact]
    public void DetectionTimeMode_UsesDetectionTime()
    {
        var resolver = new EventDateResolver(new EventDateResolutionOptions { ReferenceSource = DateReferenceSource.DetectionTime });
        var r = resolver.Resolve(new TimeOnly(10, 0, 0), fileLastWriteTime: new DateTime(2020, 1, 1), detectedAt: new DateTime(2026, 11, 11, 10, 0, 1));
        Assert.Equal(new DateTime(2026, 11, 11, 10, 0, 0), r.EventTime);
    }
}
