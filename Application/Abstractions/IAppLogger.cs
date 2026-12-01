namespace ZeissMeasurementTracking.Application.Abstractions;

public enum AppLogLevel { Debug = 0, Information = 1, Warning = 2, Error = 3 }

/// <summary>
/// Saját, minimális naplózási interfész. Szándékosan NEM a Microsoft.Extensions.Logging-ot használjuk,
/// mert az új NuGet-csomagot igényelne (a vállalati proxy jelenleg blokkolja a nuget.org-ot).
/// Később egy pár soros adapterrel ILogger-re köthető.
/// </summary>
public interface IAppLogger
{
    void Log(AppLogLevel level, string message, Exception? exception = null);
}

/// <summary>Kényelmi metódusok (extension method-ok) az IAppLogger-hez.</summary>
public static class AppLoggerExtensions
{
    public static void Debug(this IAppLogger logger, string message) => logger.Log(AppLogLevel.Debug, message);
    public static void Info(this IAppLogger logger, string message) => logger.Log(AppLogLevel.Information, message);
    public static void Warn(this IAppLogger logger, string message, Exception? ex = null) => logger.Log(AppLogLevel.Warning, message, ex);
    public static void Error(this IAppLogger logger, string message, Exception? ex = null) => logger.Log(AppLogLevel.Error, message, ex);
}
