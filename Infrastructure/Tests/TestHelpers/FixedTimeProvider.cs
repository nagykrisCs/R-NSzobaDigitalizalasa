namespace ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

/// <summary>
/// "Megállított óra" a tesztekhez. Öröklődés + polimorfizmus: a TimeProvider virtuális
/// GetUtcNow metódusát írjuk felül, így a szolgáltatás nem veszi észre, hogy nem a valódi órát kapja.
/// </summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
