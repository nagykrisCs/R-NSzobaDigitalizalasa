namespace ZeissMeasurementTracking.Domain.Enums;

/// <summary>A CALYPSO által exportált esemény típusa. A forrásfájl neve határozza meg.</summary>
public enum MeasurementEventType
{
    /// <summary>START.txt – a mérés elindult (→ T3 StartedAt).</summary>
    Start = 1,

    /// <summary>ZARAS.txt – a mérés befejeződött (→ T4 FinishedAt).</summary>
    End = 2
}
