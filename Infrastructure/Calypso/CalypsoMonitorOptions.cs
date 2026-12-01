namespace ZeissMeasurementTracking.Infrastructure.Calypso;

/// <summary>Mi történjen a CALYPSO forrásfájllal (START.txt / ZARAS.txt) beolvasás után.</summary>
public enum SourceFileHandling
{
    /// <summary>
    /// ALAPÉRTELMEZETT. A forrásfájlhoz nem nyúlunk: a tartalmát átmásoljuk a saját "inbox" mappánkba,
    /// és onnan dolgozunk. A CALYPSO működését így semmiképp nem zavarjuk.
    /// </summary>
    KeepSource = 0,

    /// <summary>
    /// A forrásfájlt áthelyezzük (atomi átnevezés) a saját inbox mappánkba – ez a forrás szempontjából
    /// törlés. CSAK akkor engedélyezett, ha AllowSourceFileRemoval = true, és meggyőződtetek róla,
    /// hogy a CALYPSO ezt elviseli (újra létrehozza a fájlt). Ha az áthelyezés nem sikerül
    /// (zárolás, jogosultság), automatikusan másolásra vált.
    /// </summary>
    MoveSource = 1
}

/// <summary>
/// A TXT-sorok formátuma. Minden elem konfigurálható.
///
/// Alapértelmezés = a megerősített CALYPSO-formátum (2026.12.):
///   fájlnév:  {DMC}start.txt / {DMC}end.txt
///   tartalom: "14:33:51                192161                   " (idő, szóközök, gépszám, szóközök, CRLF)
/// </summary>
public sealed class CalypsoLineFormatOptions
{
    /// <summary>Különleges elválasztó-érték: egy vagy több szóköz / tabulátor (fix szélességű oszlopokhoz).</summary>
    public const string Whitespace = "whitespace";

    /// <summary>Mezőelválasztó: "whitespace" (alapértelmezés), vagy egy konkrét karakter/szöveg (pl. "\t", ";").</summary>
    public string Delimiter { get; init; } = Whitespace;

    /// <summary>Elfogadott időformátumok (TimeOnly.TryParseExact, invariáns kultúra).</summary>
    public string[] TimeFormats { get; init; } = ["HH:mm:ss"];

    /// <summary>A DMC mező sorszáma a sorban; -1 = a DMC NEM a tartalomban, hanem a fájlnévben van (alapértelmezés).</summary>
    public int DmcFieldIndex { get; init; } = -1;
    public int TimeFieldIndex { get; init; } = 0;
    public int MachineFieldIndex { get; init; } = 1;

    /// <summary>Elvárt mezőszám (0 = nem ellenőrizzük, csak a fenti indexeknek kell létezniük).</summary>
    public int ExpectedFieldCount { get; init; } = 2;

    /// <summary>Fájlkódolás (pl. "utf-8", "latin1", "windows-1250"). A BOM-ot automatikusan felismeri.</summary>
    public string Encoding { get; init; } = "utf-8";
}

/// <summary>A fájlfigyelés és -feldolgozás beállításai.</summary>
public sealed class CalypsoMonitorOptions
{
    /// <summary>A mappa, ahová a CALYPSO a START.txt / ZARAS.txt fájlokat írja.</summary>
    public string WatchDirectory { get; init; } = "calypso-export";

    /// <summary>
    /// Több mérőgép esetén: géppenként egy mappa (minden CALYPSO a saját START.txt/ZARAS.txt-jét írja,
    /// ezért egy közös mappában felülírnák egymást). Ha nem üres, a WatchDirectory-t figyelmen kívül
    /// hagyjuk, és minden mappához külön figyelő indul, saját munkamappával (WorkDirectory/&lt;mappanév&gt;).
    /// </summary>
    public List<string> WatchDirectories { get; init; } = [];

    /// <summary>
    /// Igaz (alapértelmezés): minden DMC saját fájlokat kap: {DMC}{StartFileSuffix} és {DMC}{EndFileSuffix},
    /// pl. 4532…0853start.txt – a DMC a fájlnévből jön.
    /// Hamis: két fix nevű fájl van (pl. START.txt / ZARAS.txt), és a DMC a fájl tartalmában szerepel.
    /// </summary>
    public bool DmcInFileName { get; init; } = true;

    /// <summary>START fájl: a név vége (DmcInFileName = true) vagy a teljes név. Kis/nagybetű nem számít.</summary>
    public string StartFileSuffix { get; init; } = "start.txt";

    /// <summary>Befejezés (END) fájl: a név vége vagy a teljes név.</summary>
    public string EndFileSuffix { get; init; } = "end.txt";

    /// <summary>
    /// Ennél régebbi fájlokat nem dolgozunk fel (pl. első indításkor a mappában maradt több ezer régi fájl).
    /// 0 = nincs korlát. A régi előzmények tömeges betöltése az SQL Serveres változatban lesz érdemes.
    /// </summary>
    public TimeSpan MaxFileAge { get; init; } = TimeSpan.FromDays(2);

    /// <summary>
    /// Az alkalmazás saját munkamappája: inbox/ (beolvasott, még fel nem dolgozott),
    /// archive/ (sikeresen eltárolt), errors/ (hibás tartalom).
    /// </summary>
    public string WorkDirectory { get; init; } = "calypso-work";

    public SourceFileHandling SourceFileHandling { get; init; } = SourceFileHandling.KeepSource;

    /// <summary>
    /// Biztonsági kapcsoló: amíg false, a forrásfájlt SOHA nem töröljük/helyezzük át,
    /// akkor sem, ha a SourceFileHandling = MoveSource.
    /// </summary>
    public bool AllowSourceFileRemoval { get; init; } = false;

    /// <summary>
    /// true: a sikeresen feldolgozott fájlok az archive/ mappába kerülnek (ajánlott, auditálható).
    /// false: sikeres adatbázis-mentés UTÁN töröljük őket az inboxból (a forrást ez nem érinti).
    /// </summary>
    public bool ArchiveProcessedFiles { get; init; } = true;

    /// <summary>Időszakos ellenőrzés (a FileSystemWatcher kiegészítése, kimaradt események esetére).</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Ennyi ideig nem változhat a fájl mérete/ideje, mielőtt beolvassuk ("írás befejeződött").</summary>
    public TimeSpan StabilityDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Ha a tartalom formailag hibás (pl. félig kiírt sor), ennyi ideig várunk, hátha még íródik.
    /// Utána a tartalom feldolgozásra kerül, a hibás sorok az errors/ mappába.
    /// </summary>
    public TimeSpan IncompleteContentGracePeriod { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Adatbázis-hiba után ennyi idő múlva próbáljuk újra az inbox feldolgozását.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    public CalypsoLineFormatOptions Format { get; init; } = new();

    /// <summary>
    /// Melyik eseményt jelenti ez a fájlnév, és (ha a névben van) mi a DMC. Null: nem CALYPSO-eseményfájl.
    /// A "start" végződést nézzük előbb, így egy "…start.txt" sosem számít "…end.txt"-nek.
    /// </summary>
    public (Domain.Enums.MeasurementEventType Type, string? DmcId)? Classify(string fileName)
    {
        foreach (var (suffix, type) in new[] { (StartFileSuffix, Domain.Enums.MeasurementEventType.Start), (EndFileSuffix, Domain.Enums.MeasurementEventType.End) })
        {
            if (DmcInFileName)
            {
                if (fileName.Length > suffix.Length && fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return (type, fileName[..^suffix.Length].Trim());
            }
            else if (string.Equals(fileName, suffix, StringComparison.OrdinalIgnoreCase))
            {
                return (type, null);
            }
        }
        return null;
    }

    /// <summary>A fájlnév egy eseményhez (a demo-szimulátor és a tesztek használják).</summary>
    public string FileNameFor(Domain.Enums.MeasurementEventType type, string dmcId)
    {
        var suffix = type == Domain.Enums.MeasurementEventType.Start ? StartFileSuffix : EndFileSuffix;
        return DmcInFileName ? dmcId + suffix : suffix;
    }

    /// <summary>Minden figyelt mappához egy beállításkészlet (egy mappa = egy figyelő).</summary>
    public IReadOnlyList<CalypsoMonitorOptions> PerDirectory()
    {
        if (WatchDirectories.Count == 0) return [this];

        return WatchDirectories.Select(directory => new CalypsoMonitorOptions
        {
            WatchDirectory = directory,
            WorkDirectory = Path.Combine(WorkDirectory, SafeName(directory)),
            DmcInFileName = DmcInFileName,
            StartFileSuffix = StartFileSuffix,
            EndFileSuffix = EndFileSuffix,
            MaxFileAge = MaxFileAge,
            SourceFileHandling = SourceFileHandling,
            AllowSourceFileRemoval = AllowSourceFileRemoval,
            ArchiveProcessedFiles = ArchiveProcessedFiles,
            PollInterval = PollInterval,
            StabilityDelay = StabilityDelay,
            IncompleteContentGracePeriod = IncompleteContentGracePeriod,
            RetryDelay = RetryDelay,
            Format = Format
        }).ToList();
    }

    private static string SafeName(string directory)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "source" : name;
    }
}
