namespace ZeissMeasurementTracking.Application.Exceptions;

/// <summary>A keresett rekord nem létezik. (Nem üzleti szabály megsértése, ezért nem DomainException.)</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}
