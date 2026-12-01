using ZeissMeasurementTracking.Common;

namespace ZeissMeasurementTracking.Infrastructure.Configuration;

/// <summary>Az appsettings.json "Web" szekciója.</summary>
public sealed class WebSettings
{
    /// <summary>
    /// Figyelési cím. Alapértelmezés: csak ezen a gépen érhető el. Hálózati eléréshez (pl. http://0.0.0.0:5080)
    /// IT-engedély / tűzfalszabály kell, és jelenleg NINCS bejelentkezés – csak belső hálózaton!
    /// </summary>
    public string Urls { get; init; } = AppConstants.DefaultUrl;

    /// <summary>A webszerver futtatja-e a START/ZARAS figyelőt is (normál esetben igen).</summary>
    public bool MonitorEnabled { get; init; } = true;

    /// <summary>Frissítési gyakoriság a böngészőben.</summary>
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromSeconds(5);

    public DemoOptions Demo { get; init; } = new();
}

/// <summary>Bemutató mód: fiktív CALYPSO START/ZARAS fájlokat ír a figyelt mappákba.</summary>
public sealed class DemoOptions
{
    public bool Enabled { get; init; }

    /// <summary>A szimulált ciklusidők szorzója (1 = valós idő; 0,2 = ötször gyorsabb bemutató).</summary>
    public double TimeScale { get; init; } = 1.0;
}
