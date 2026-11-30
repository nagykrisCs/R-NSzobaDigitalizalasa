namespace ZeissMeasurementTracking.Domain.Exceptions;

/// <summary>
/// Az üzleti szabályok megsértését jelző kivételek közös őse.
/// A felhasználói felület elég, ha ezt az egy típust kapja el – az összes leszármazottat
/// (öröklődés + polimorfizmus) ugyanúgy, felhasználóbarát üzenettel tudja megjeleníteni.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}

/// <summary>Hibás vagy hiányzó alapadat (pl. üres DMC, érvénytelen prioritás).</summary>
public sealed class InvalidMeasurementDataException : DomainException
{
    public InvalidMeasurementDataException(string message) : base(message) { }
}

/// <summary>Az időbélyegek sorrendje sérülne (pl. a mérés vége korábbi, mint a kezdete).</summary>
public sealed class InvalidTimestampOrderException : DomainException
{
    public InvalidTimestampOrderException(string message) : base(message) { }
}
