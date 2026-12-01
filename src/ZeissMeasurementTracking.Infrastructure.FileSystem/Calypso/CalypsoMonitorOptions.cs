namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;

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

/// <summary>A TXT-sorok formátuma. Minden elem konfigurálható, mert a pontos formátum még nem végleges.</summary>
public sealed class CalypsoLineFormatOptions
{
    /// <summary>Mezőelválasztó. A megerősített ZARAS-minta alapján TAB.</summary>
    public string Delimiter { get; init; } = "\t";

    /// <summary>Elfogadott időformátumok (TimeOnly.TryParseExact, invariáns kultúra).</summary>
    public string[] TimeFormats { get; init; } = ["HH:mm:ss"];

    public int DmcFieldIndex { get; init; } = 0;
    public int TimeFieldIndex { get; init; } = 1;
    public int MachineFieldIndex { get; init; } = 2;

    /// <summary>Elvárt mezőszám (0 = nem ellenőrizzük, csak a fenti indexeknek kell létezniük).</summary>
    public int ExpectedFieldCount { get; init; } = 3;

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

    /// <summary>START esemény fájlneve (kis/nagybetű nem számít).</summary>
    public string StartFileName { get; init; } = "START.txt";

    /// <summary>Befejezés (END) esemény fájlneve.</summary>
    public string EndFileName { get; init; } = "ZARAS.txt";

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

    /// <summary>Minden figyelt mappához egy beállításkészlet (egy mappa = egy figyelő).</summary>
    public IReadOnlyList<CalypsoMonitorOptions> PerDirectory()
    {
        if (WatchDirectories.Count == 0) return [this];

        return WatchDirectories.Select(directory => new CalypsoMonitorOptions
        {
            WatchDirectory = directory,
            WorkDirectory = Path.Combine(WorkDirectory, SafeName(directory)),
            StartFileName = StartFileName,
            EndFileName = EndFileName,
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
