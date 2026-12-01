using System.Text.Json;
using System.Text.Json.Serialization;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Common;
using ZeissMeasurementTracking.Infrastructure.Calypso;
using ZeissMeasurementTracking.Infrastructure.Estimation;
using ZeissMeasurementTracking.Infrastructure.Logging;
using ZeissMeasurementTracking.Infrastructure.Persistence;

namespace ZeissMeasurementTracking.Infrastructure.Configuration;

/// <summary>
/// Az appsettings.json teljes tartalma, szekciónként. Egyetlen beállításfájl van az egész alkalmazáshoz.
///
/// Beolvasás System.Text.Json-nal (a .NET része). Minden szekció és mező opcionális: ami hiányzik,
/// az alapértelmezett értéket kapja. A "Logging" szekciót az ASP.NET Core saját maga olvassa
/// (a keretrendszer naplózási szintjei); a mi fájlnaplónk beállítása az "AppLog".
/// </summary>
public sealed class AppSettings
{
    /// <summary>Webszerver: cím, frissítés, demo mód.</summary>
    public WebSettings Web { get; init; } = new();

    /// <summary>A mérőszoba elrendezése (gépek a térképen).</summary>
    public RoomLayoutOptions Room { get; init; } = new();

    /// <summary>Hátralévő idő becslése (DMC → alkatrész, mintaszám, túllépés).</summary>
    public EstimationOptions Estimation { get; init; } = new();

    /// <summary>A vállalati ciklusidő-adatbázis exportja (CSV).</summary>
    public ReferenceCycleTimeOptions CycleTimeDatabase { get; init; } = new();

    /// <summary>START.txt / ZARAS.txt figyelése.</summary>
    public CalypsoMonitorOptions CalypsoMonitor { get; init; } = new();

    /// <summary>START/ZARAS párosítás és dátum-kikövetkeztetés.</summary>
    public CalypsoIngestionOptions Ingestion { get; init; } = new();

    /// <summary>Adattárolás. Jelenleg JSON-fájl; később SQL Server (EF Core) – akkor ide kerül a kapcsolati sztring.</summary>
    public JsonStoreOptions Storage { get; init; } = new();

    /// <summary>Az alkalmazás saját napló(fájl)ja.</summary>
    public LoggingOptions AppLog { get; init; } = new();

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppSettings Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"A beállításfájl ({AppConstants.SettingsFileName}) nem található: {Path.GetFullPath(path)}", path);

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<AppSettings>(stream, SerializerOptions)
               ?? throw new InvalidDataException($"Üres beállításfájl: {path}");
    }
}
