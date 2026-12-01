using ZeissMeasurementTracking.Application.Abstractions;

namespace ZeissMeasurementTracking.Infrastructure.Tests.TestHelpers;

/// <summary>Teszt-napló: az üzeneteket listába gyűjti, hogy ellenőrizhetők legyenek.</summary>
public sealed class ListLogger : IAppLogger
{
    public List<(AppLogLevel Level, string Message)> Entries { get; } = [];

    public void Log(AppLogLevel level, string message, Exception? exception = null)
    {
        lock (Entries) Entries.Add((level, message));
    }
}
