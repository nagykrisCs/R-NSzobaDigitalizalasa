using System.Globalization;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;

/// <summary>
/// Az inbox-fájlok neve hordozza a feldolgozáshoz szükséges metaadatokat, így újraindítás után
/// is minden információ megvan (nincs szükség külön állapotfájlra):
///
///   {forrásfájl utolsó módosítása}_{észlelés ideje}_{Start|End}_{tartalom-hash}.txt
///   pl. 20261111T103341.1234567_20261111T103341.5000000_End_9f2c4a1b7d3e6f80.txt
///
/// A név elején álló időbélyeg miatt a névsorrend = időrend, így az inbox időrendben dolgozható fel
/// (pl. egy END nem előzi meg a hozzá tartozó STARTot csak azért, mert később olvastuk be).
/// </summary>
internal sealed record InboxFileName(DateTime SourceLastWriteTime, DateTime DetectedAt, MeasurementEventType EventType, string ContentHash)
{
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'.'fffffff";

    public string FileName =>
        $"{SourceLastWriteTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}_" +
        $"{DetectedAt.ToString(TimeFormat, CultureInfo.InvariantCulture)}_{EventType}_{ContentHash}.txt";

    public static bool TryParse(string fileName, out InboxFileName? result)
    {
        result = null;
        if (!fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return false;

        var parts = Path.GetFileNameWithoutExtension(fileName).Split('_');
        if (parts.Length != 4) return false;

        if (!DateTime.TryParseExact(parts[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastWrite)) return false;
        if (!DateTime.TryParseExact(parts[1], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var detected)) return false;
        if (!Enum.TryParse<MeasurementEventType>(parts[2], ignoreCase: false, out var type) || !Enum.IsDefined(type)) return false;
        if (parts[3].Length == 0) return false;

        result = new InboxFileName(lastWrite, detected, type, parts[3]);
        return true;
    }
}
