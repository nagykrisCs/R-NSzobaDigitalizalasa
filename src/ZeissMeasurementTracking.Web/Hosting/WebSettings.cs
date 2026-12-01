using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZeissMeasurementTracking.Web.Hosting;

/// <summary>A calypso-settings.json "Web" szekciója.</summary>
public sealed class WebSettings
{
    /// <summary>
    /// Figyelési cím. Alapértelmezés: csak ezen a gépen érhető el. Hálózati eléréshez (pl. http://0.0.0.0:5080)
    /// IT-engedély / tűzfalszabály kell, és jelenleg NINCS bejelentkezés – csak belső hálózaton!
    /// </summary>
    public string Urls { get; init; } = "http://localhost:5080";

    /// <summary>
    /// A webszerver futtatja-e a START/ZARAS figyelőt is. Egyszerre csak EGY folyamat írja ugyanazt az
    /// adatfájlt (ne fusson mellette a Watcher ugyanazzal a JsonStore-ral).
    /// </summary>
    public bool MonitorEnabled { get; init; } = true;

    /// <summary>Frissítési gyakoriság a böngészőben.</summary>
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromSeconds(5);

    public DemoOptions Demo { get; init; } = new();

    public static WebSettings Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        if (!document.RootElement.TryGetProperty("Web", out var section)) return new WebSettings();

        return section.Deserialize<WebSettings>(new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        }) ?? new WebSettings();
    }
}

/// <summary>Bemutató mód: fiktív CALYPSO START/ZARAS fájlokat ír a figyelt mappákba.</summary>
public sealed class DemoOptions
{
    public bool Enabled { get; init; }

    /// <summary>A szimulált ciklusidők szorzója (1 = valós idő; 0,2 = ötször gyorsabb bemutató).</summary>
    public double TimeScale { get; init; } = 1.0;
}
