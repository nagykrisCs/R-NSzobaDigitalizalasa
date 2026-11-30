using System.Text;
using ZeissMeasurementTracking.Application.Abstractions;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Logging;

public sealed class LoggingOptions
{
    public AppLogLevel MinimumLevel { get; init; } = AppLogLevel.Information;

    /// <summary>Naplómappa; napi fájlok: calypso-ÉÉÉÉHHNN.log. Üres = csak konzol.</summary>
    public string Directory { get; init; } = "logs";
}

/// <summary>
/// Egyszerű, szálbiztos napló: konzolra (színezve) és napi naplófájlba ír. Csak beépített .NET-et használ.
/// A naplózás hibája (pl. tele a lemez) soha nem állíthatja le a feldolgozást.
/// </summary>
public sealed class ConsoleFileLogger : IAppLogger
{
    private readonly LoggingOptions _options;
    private readonly string? _directory;
    private readonly object _lock = new();

    public ConsoleFileLogger(LoggingOptions options)
    {
        _options = options;
        if (!string.IsNullOrWhiteSpace(options.Directory))
        {
            _directory = Path.GetFullPath(options.Directory);
            System.IO.Directory.CreateDirectory(_directory);
        }
    }

    public void Log(AppLogLevel level, string message, Exception? exception = null)
    {
        if (level < _options.MinimumLevel) return;

        var now = DateTime.Now;
        var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{Label(level)}] {message}";
        if (exception is not null)
            line += $"{Environment.NewLine}    {exception.GetType().Name}: {exception.Message}";

        lock (_lock)
        {
            var previous = Console.ForegroundColor;
            Console.ForegroundColor = level switch
            {
                AppLogLevel.Error => ConsoleColor.Red,
                AppLogLevel.Warning => ConsoleColor.Yellow,
                AppLogLevel.Debug => ConsoleColor.DarkGray,
                _ => previous
            };
            Console.WriteLine(line);
            Console.ForegroundColor = previous;

            if (_directory is null) return;
            try
            {
                // A fájlba a teljes stack trace is bekerül (hibakereséshez).
                var fileLine = exception is null ? line : $"{line}{Environment.NewLine}{exception}";
                File.AppendAllText(Path.Combine(_directory, $"calypso-{now:yyyyMMdd}.log"),
                    fileLine + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"(Naplófájl nem írható: {ex.Message})");
            }
        }
    }

    private static string Label(AppLogLevel level) => level switch
    {
        AppLogLevel.Debug => "DBG",
        AppLogLevel.Information => "INF",
        AppLogLevel.Warning => "WRN",
        _ => "ERR"
    };
}
