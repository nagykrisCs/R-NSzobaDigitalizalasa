using ZeissMeasurementTracking.Domain.Exceptions;

namespace ZeissMeasurementTracking.Domain.Common;

/// <summary>Közös bemeneti ellenőrzések a domain entitásokhoz (hogy ne duplikálódjanak).</summary>
internal static class DomainGuard
{
    public static string Identifier(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidMeasurementDataException($"A(z) {fieldName} megadása kötelező.");

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new InvalidMeasurementDataException($"A(z) {fieldName} legfeljebb {maxLength} karakter lehet.");

        return trimmed;
    }

    public static string Text(string? value, string fieldName, int maxLength)
    {
        value ??= string.Empty;
        if (value.Length > maxLength)
            throw new InvalidMeasurementDataException($"A(z) {fieldName} legfeljebb {maxLength} karakter lehet.");
        return value;
    }
}
