using System.Globalization;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.Calypso;

/// <summary>
/// Az inbox-fájlok neve hordozza a feldolgozáshoz szükséges metaadatokat, így újraindítás után
/// is minden információ megvan (nincs szükség külön állapotfájlra):
///
///   {forrás utolsó módosítása}_{észlelés ideje}_{Start|End}_{tartalom-hash}_{eredeti fájlnév}
///   pl. 20261111T103341.1234567_20261111T103341.5000000_End_9f2c4a1b7d3e6f80_4532…0853end.txt
///
/// Az eredeti fájlnév azért kell, mert a DMC abban van. A név elején álló időbélyeg miatt a
/// névsorrend = időrend, így az inbox időrendben dolgozható fel.
/// </summary>
internal sealed record InboxFileName(DateTime SourceLastWriteTime, DateTime DetectedAt, MeasurementEventType EventType, string ContentHash, string OriginalFileName)
{
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'.'fffffff";

    public string FileName =>
        $"{SourceLastWriteTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}_" +
        $"{DetectedAt.ToString(TimeFormat, CultureInfo.InvariantCulture)}_{EventType}_{ContentHash}_{OriginalFileName}";

    public static bool TryParse(string fileName, out InboxFileName? result)
    {
        result = null;
        var parts = fileName.Split('_', 5);   // az eredeti fájlnévben is lehet '_' → az utolsó rész "maradék"
        if (parts.Length != 5 || parts[4].Length == 0) return false;

        if (!DateTime.TryParseExact(parts[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastWrite)) return false;
        if (!DateTime.TryParseExact(parts[1], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var detected)) return false;
        if (!Enum.TryParse<MeasurementEventType>(parts[2], ignoreCase: false, out var type) || !Enum.IsDefined(type)) return false;
        if (parts[3].Length == 0) return false;

        result = new InboxFileName(lastWrite, detected, type, parts[3], parts[4]);
        return true;
    }
}
