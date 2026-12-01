using ZeissMeasurementTracking.Domain.Entities;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Domain.Exceptions;
using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Infrastructure.Tests.DomainTests;

public class MeasurementTests
{
    private static readonly DateTime Base = new(2026, 11, 11, 10, 0, 0);

    private static Measurement NewMeasurement() => new("DMC-TEST", "192161", 2);

    [Theory]
    [InlineData("", "192161")]
    [InlineData("   ", "192161")]
    [InlineData("DMC", "")]
    public void Constructor_RejectsEmptyIdentifiers(string dmc, string machine) =>
        Assert.Throws<InvalidMeasurementDataException>(() => new Measurement(dmc, machine, 1));

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public void Constructor_RejectsPriorityOutsideRange(int priority) =>
        Assert.Throws<InvalidMeasurementDataException>(() => new Measurement("DMC", "M1", priority));

    [Fact]
    public void Constructor_TrimsIdentifiers()
    {
        var m = new Measurement("  DMC-1 ", " 192161 ", 1);
        Assert.Equal("DMC-1", m.DmcId);
        Assert.Equal("192161", m.MachineId);
    }

    [Fact]
    public void RecordTimestamp_RejectsFinishBeforeStart()
    {
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Started, Base);
        Assert.Throws<InvalidTimestampOrderException>(() =>
            m.RecordTimestamp(TimestampType.Finished, Base.AddMinutes(-1)));
        Assert.Null(m.FinishedAt); // a hibás érték nem került be
    }

    [Fact]
    public void RecordTimestamp_ChecksOrderAcrossMissingTimestamps()
    {
        // T4 hiányzik, de T5 akkor sem lehet korábbi T3-nál.
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Started, Base);
        Assert.Throws<InvalidTimestampOrderException>(() =>
            m.RecordTimestamp(TimestampType.Confirmed, Base.AddMinutes(-5)));
    }

    [Fact]
    public void RecordTimestamp_RejectsEarlierEventSetAfterLaterOne()
    {
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Finished, Base);
        Assert.Throws<InvalidTimestampOrderException>(() =>
            m.RecordTimestamp(TimestampType.Registered, Base.AddMinutes(1)));
    }

    [Fact]
    public void RecordTimestamp_AllowsEqualTimestamps()
    {
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Finished, Base);
        m.RecordTimestamp(TimestampType.Confirmed, Base);
        Assert.Equal(TimeSpan.Zero, m.CalculateDurations().PostMeasurementDelay);
    }

    [Fact]
    public void CalculateDurations_ComputesAllSegments()
    {
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Registered, Base);
        m.RecordTimestamp(TimestampType.Arrived, Base.AddMinutes(30));
        m.RecordTimestamp(TimestampType.Started, Base.AddMinutes(45));
        m.RecordTimestamp(TimestampType.Finished, Base.AddMinutes(60));
        m.RecordTimestamp(TimestampType.Confirmed, Base.AddMinutes(75));

        var d = m.CalculateDurations();
        Assert.Equal(TimeSpan.FromMinutes(30), d.RegistrationToArrival);
        Assert.Equal(TimeSpan.FromMinutes(15), d.WaitingAndPreparation);
        Assert.Equal(TimeSpan.FromMinutes(15), d.MeasurementCycle);
        Assert.Equal(TimeSpan.FromMinutes(15), d.PostMeasurementDelay);
        Assert.Equal(TimeSpan.FromMinutes(75), d.TotalLeadTime);
        Assert.Equal(TimeSpan.FromMinutes(60), d.NonMeasurementTime);
        Assert.True(m.IsComplete);
    }

    [Fact]
    public void CalculateDurations_ReturnsNullForSegmentsWithMissingTimestamps()
    {
        // A jelenlegi CALYPSO-helyzet: T4 ismeretlen.
        var m = NewMeasurement();
        m.RecordTimestamp(TimestampType.Registered, Base);
        m.RecordTimestamp(TimestampType.Started, Base.AddMinutes(10));
        m.RecordTimestamp(TimestampType.Confirmed, Base.AddMinutes(40));

        var d = m.CalculateDurations();
        Assert.Null(d.MeasurementCycle);
        Assert.Null(d.PostMeasurementDelay);
        Assert.Null(d.NonMeasurementTime);
        Assert.Equal(TimeSpan.FromMinutes(40), d.TotalLeadTime);
        Assert.Equal([TimestampType.Arrived, TimestampType.Finished], m.GetMissingTimestamps());
    }

    [Fact]
    public void Status_FollowsLatestRecordedTimestamp()
    {
        var m = NewMeasurement();
        Assert.Equal(MeasurementStatus.Created, m.Status);

        m.RecordTimestamp(TimestampType.Started, Base);
        Assert.Equal(MeasurementStatus.InProgress, m.Status);

        m.RecordTimestamp(TimestampType.Confirmed, Base.AddMinutes(20));
        Assert.Equal(MeasurementStatus.Confirmed, m.Status);

        m.ClearTimestamp(TimestampType.Confirmed);
        Assert.Equal(MeasurementStatus.InProgress, m.Status);
    }

    [Fact]
    public void ProcessSegment_StepsCoverTheWholeLeadTime()
    {
        // A négy részszakasz láncot alkot T1-től T5-ig – ha valaki elrontja a definíciókat, ez jelez.
        var steps = ProcessSegment.Steps;
        Assert.Equal(ProcessSegment.TotalLeadTime.From, steps[0].From);
        Assert.Equal(ProcessSegment.TotalLeadTime.To, steps[^1].To);
        for (var i = 1; i < steps.Count; i++)
            Assert.Equal(steps[i - 1].To, steps[i].From);
    }
}
