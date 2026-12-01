using ZeissMeasurementTracking.Common;

namespace ZeissMeasurementTracking.Infrastructure.Configuration;

/// <summary>
/// A program "gyökérmappája", amelyhez képest a beállításokban lévő relatív utak értendők.
///  - Fejlesztés (dotnet run / Visual Studio): a projektmappa (itt van az Infrastructure/Web/wwwroot).
///  - Telepítve (publish, Windows-szolgáltatás – ahol a munkakönyvtár pl. C:\Windows\System32): a program mappája.
/// </summary>
public static class ContentRoot
{
    public static string Resolve()
    {
        var current = Directory.GetCurrentDirectory();
        return Directory.Exists(Path.Combine(current, AppConstants.WebRootPath)) ? current : AppContext.BaseDirectory;
    }
}
