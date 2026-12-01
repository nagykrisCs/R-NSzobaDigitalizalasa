using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Services;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

public class MeasurementEventMatcherTests
{
    private static readonly DateTime T0 = new(2026, 11, 11, 10, 0, 0);
    private readonly MeasurementEventMatcher _matcher = new(TimeSpan.FromHours(12));
    private readonly List<Measurement> _store = [];

    private static MeasurementEvent Event(MeasurementEventType type, DateTime time, string dmc = "DMC", string machine = "192161", bool uncertain = false) =>
        new(type, dmc, machine, TimeOnly.FromDateTime(time), time, time, uncertain, type == MeasurementEventType.Start ? "START.txt" : "ZARAS.txt", "raw", time);

    /// <summary>Egy esemény feldolgozása + az új mérés "eltárolása" a memóriabeli listába.</summary>
    private MatchResult Apply(MeasurementEvent evt)
    {
        var result = _matcher.Match(evt, _store);
        if (result.IsNewMeasurement) _store.Add(result.Measurement!);
        return result;
    }

    [Fact]
    public void StartThenEnd_ProducesOneCycle_WithActualCycleTime()
    {
        Assert.Equal(EventMatchOutcome.NewMeasurementStarted, Apply(Event(MeasurementEventType.Start, T0)).Outcome);
        var end = Apply(Event(MeasurementEventType.End, T0.AddMinutes(15)));

        Assert.Equal(EventMatchOutcome.EndMatchedToStart, end.Outcome);
        Assert.Equal(TimeSpan.FromMinutes(15), Assert.Single(_store).ActualCycleTime);
    }

    [Fact]
    public void EndWithoutStart_IsOrphan_AndLaterStartCompletesIt()
    {
        var end = Apply(Event(MeasurementEventType.End, T0.AddMinutes(15)));
        Assert.Equal(EventMatchOutcome.OrphanEndRecorded, end.Outcome);
        Assert.True(end.Measurement!.HasIssue(MeasurementIssues.StartMissing));

        var start = Apply(Event(MeasurementEventType.Start, T0));   // sorrenden kívül érkezik
        Assert.Equal(EventMatchOutcome.StartMatchedToEarlierEnd, start.Outcome);
        var m = Assert.Single(_store);
        Assert.Equal(TimeSpan.FromMinutes(15), m.ActualCycleTime);
        Assert.Equal(MeasurementIssues.None, m.Issues);
    }

    [Fact]
    public void SameDmcMeasuredTwice_CreatesTwoCycles_EachEndMatchesLatestStart()
    {
        Apply(Event(MeasurementEventType.Start, T0));
        Apply(Event(MeasurementEventType.End, T0.AddMinutes(10)));
        Apply(Event(MeasurementEventType.Start, T0.AddMinutes(30)));
        Apply(Event(MeasurementEventType.End, T0.AddMinutes(45)));

        Assert.Equal(2, _store.Count);
        Assert.Equal([TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(15)], _store.Select(m => m.ActualCycleTime!.Value));
    }

    [Fact]
    public void DifferentMachine_IsNotMatched()
    {
        Apply(Event(MeasurementEventType.Start, T0, machine: "192161"));
        var end = Apply(Event(MeasurementEventType.End, T0.AddMinutes(5), machine: "192162"));
        Assert.Equal(EventMatchOutcome.OrphanEndRecorded, end.Outcome);
    }

    [Fact]
    public void EndBeforeStart_NeverProducesNegativeDuration()
    {
        Apply(Event(MeasurementEventType.Start, T0));
        var end = Apply(Event(MeasurementEventType.End, T0.AddMinutes(-5)));
        Assert.Equal(EventMatchOutcome.OrphanEndRecorded, end.Outcome);
        Assert.All(_store, m => Assert.True(m.ActualCycleTime is null || m.ActualCycleTime >= TimeSpan.Zero));
    }

    [Fact]
    public void StartOlderThanMaxCycle_IsNotMatched()
    {
        Apply(Event(MeasurementEventType.Start, T0));
        Assert.Equal(EventMatchOutcome.OrphanEndRecorded, Apply(Event(MeasurementEventType.End, T0.AddHours(13))).Outcome);
    }

    [Fact]
    public void RepeatedEvents_AreDuplicates()
    {
        Apply(Event(MeasurementEventType.Start, T0));
        Assert.Equal(EventMatchOutcome.Duplicate, Apply(Event(MeasurementEventType.Start, T0)).Outcome);
        Apply(Event(MeasurementEventType.End, T0.AddMinutes(5)));
        Assert.Equal(EventMatchOutcome.Duplicate, Apply(Event(MeasurementEventType.End, T0.AddMinutes(5))).Outcome);
        Assert.Single(_store);
    }

    [Fact]
    public void SecondDifferentEnd_ForClosedCycle_IsFlaggedAsConflict()
    {
        Apply(Event(MeasurementEventType.Start, T0));
        Apply(Event(MeasurementEventType.End, T0.AddMinutes(5)));
        var second = Apply(Event(MeasurementEventType.End, T0.AddMinutes(7)));

        Assert.Equal(EventMatchOutcome.OrphanEndRecorded, second.Outcome);
        Assert.All(_store, m => Assert.True(m.HasIssue(MeasurementIssues.ConflictingEvents)));
    }

    [Fact]
    public void CycleAcrossMidnight_IsMatched()
    {
        var start = new DateTime(2026, 11, 11, 23, 55, 0);
        Apply(Event(MeasurementEventType.Start, start));
        Apply(Event(MeasurementEventType.End, start.AddMinutes(12.5)));
        Assert.Equal(TimeSpan.FromMinutes(12.5), Assert.Single(_store).ActualCycleTime);
    }

    [Fact]
    public void UncertainDate_IsFlaggedOnMeasurement()
    {
        var result = Apply(Event(MeasurementEventType.Start, T0, uncertain: true));
        Assert.True(result.Measurement!.HasIssue(MeasurementIssues.DateUncertain));
    }
}
