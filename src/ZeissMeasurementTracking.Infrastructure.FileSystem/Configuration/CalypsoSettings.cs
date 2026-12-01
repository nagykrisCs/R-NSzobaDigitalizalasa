using System.Text.Json;
using System.Text.Json.Serialization;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Estimation;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Logging;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Persistence;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;

/// <summary>
/// A calypso-settings.json teljes tartalma. Beolvasás System.Text.Json-nal (beépített),
/// így nem kell hozzá a Microsoft.Extensions.Configuration.Binder NuGet-csomag.
/// Minden mező opcionális: ami hiányzik, az az alapértelmezett értéket kapja.
/// </summary>
public sealed class CalypsoSettings
{
    public CalypsoMonitorOptions Monitor { get; init; } = new();
    public CalypsoIngestionOptions Ingestion { get; init; } = new();
    public JsonStoreOptions JsonStore { get; init; } = new();
    public LoggingOptions Logging { get; init; } = new();

    // --- mérőszoba-térkép / hátralévő idő ---
    public EstimationOptions Estimation { get; init; } = new();
    public ReferenceCycleTimeOptions ReferenceCycleTimes { get; init; } = new();
    public RoomLayoutOptions Room { get; init; } = new();

    public static CalypsoSettings Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"A beállításfájl nem található: {Path.GetFullPath(path)}", path);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        };

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<CalypsoSettings>(stream, options)
               ?? throw new InvalidDataException($"Üres beállításfájl: {path}");
    }
}
