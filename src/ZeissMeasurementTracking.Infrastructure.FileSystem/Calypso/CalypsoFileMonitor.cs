using System.Security.Cryptography;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Application.Common;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.FileSystem.Calypso;

/// <summary>
/// A feldolgozás "bemenete": egy pillanatkép eltárolása. A host (konzol / watcher) adja meg, hogy
/// pontosan hogyan – pl. minden híváshoz új DI-scope-ot és DbContext-et nyit. Ha kivételt dob,
/// a fájl az inboxban marad, és később újrapróbáljuk.
/// </summary>
public delegate Task<IngestionResult> IngestSnapshotAsync(CalypsoFileSnapshot snapshot, CancellationToken ct);

/// <summary>
/// A CALYPSO START.txt / ZARAS.txt fájlok figyelése és biztonságos feldolgozása.
///
/// KÉT FÁZIS, szándékosan szétválasztva:
///
///  1. RÖGZÍTÉS (capture) – minél gyorsabban, mert a CALYPSO a következő méréskor felülírhatja a fájlt:
///     változás észlelése (FileSystemWatcher + időszakos ellenőrzés) → várakozás, amíg a fájl mérete és
///     módosítási ideje stabil → olvasás ÍRÁST NEM BLOKKOLÓ módon (FileShare.ReadWrite|Delete, hogy a
///     CALYPSO-t soha ne akadályozzuk) → újraellenőrzés, hogy olvasás közben nem változott-e → a pontos
///     bájtok tartós mentése a saját inbox/ mappába (atomi átnevezéssel).
///
///  2. FELDOLGOZÁS (ingest) – az inbox fájljai időrendben: parse → adatbázis-mentés → CSAK sikeres
///     mentés UTÁN archiválás/törlés. Hiba esetén a fájl az inboxban marad, és újrapróbáljuk.
///     Ha az adatbázis átmenetileg nem elérhető, az 1. fázis ettől még tovább fut, így az addig
///     érkező események sem vesznek el.
///
/// Duplikáció elleni védelem: memóriában a legutóbb rögzített tartalom hash-e (fájlonként), tartósan pedig
/// az adatbázis (egyedi index az eseményeken) – újraindítás után a forrásfájl újraolvasott tartalma
/// "duplikátum"-ként kerül felismerésre.
///
/// KORLÁT (őszintén): a FileSystemWatcher NEM garantálja, hogy minden változásról értesítést kapunk
/// (puffer-túlcsordulás, hálózati meghajtó), ezért van időszakos ellenőrzés is. Ha viszont a CALYPSO
/// gyorsabban írja felül a fájlt, mint ahogy beolvassuk (két írás egy ellenőrzési perióduson belül),
/// a köztes tartalom elveszhet. Ezt az alkalmazás csak utólag tudja jelezni (pl. EndMissing jelzés,
/// ha egy START után nem jött ZARAS).
/// </summary>
public sealed class CalypsoFileMonitor : IDisposable
{
    private const string EmptyContentMarker = "<empty>";
    private static readonly TimeSpan MinRescanDelay = TimeSpan.FromMilliseconds(100);

    private readonly CalypsoMonitorOptions _options;
    private readonly CalypsoEventFileParser _parser;
    private readonly IngestSnapshotAsync _ingest;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;

    private readonly string _watchDirectory;
    private readonly string _inboxDirectory;
    private readonly string _archiveDirectory;
    private readonly string _errorDirectory;
    private readonly TrackedSource[] _sources;
    private readonly bool _moveSourceEnabled;

    private readonly SemaphoreSlim _signal = new(0, 1);
    private FileSystemWatcher? _watcher;
    private volatile bool _watcherFailed;
    private bool _missingDirectoryLogged;
    private bool _rescanSoon;
    private DateTime _inboxRetryAtUtc = DateTime.MinValue;

    public CalypsoFileMonitor(
        CalypsoMonitorOptions options,
        IngestSnapshotAsync ingest,
        IAppLogger logger,
        TimeProvider? timeProvider = null)
    {
        _options = options;
        _parser = new CalypsoEventFileParser(options.Format);
        _ingest = ingest;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;

        _watchDirectory = Path.GetFullPath(options.WatchDirectory);
        var work = Path.GetFullPath(options.WorkDirectory);
        _inboxDirectory = Path.Combine(work, "inbox");
        _archiveDirectory = Path.Combine(work, "archive");
        _errorDirectory = Path.Combine(work, "errors");

        _sources =
        [
            new TrackedSource(MeasurementEventType.Start, options.StartFileName, Path.Combine(_watchDirectory, options.StartFileName)),
            new TrackedSource(MeasurementEventType.End, options.EndFileName, Path.Combine(_watchDirectory, options.EndFileName)),
        ];

        _moveSourceEnabled = options.SourceFileHandling == SourceFileHandling.MoveSource && options.AllowSourceFileRemoval;
        if (options.SourceFileHandling == SourceFileHandling.MoveSource && !options.AllowSourceFileRemoval)
            _logger.Warn("SourceFileHandling = MoveSource, de AllowSourceFileRemoval = false → a forrásfájlokat NEM helyezzük át, csak másoljuk.");
    }

    /// <summary>Folyamatos figyelés a leállításig (Ctrl+C / CancellationToken).</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        _logger.Info($"CALYPSO figyelés indul. Forrás: {_watchDirectory} ({_options.StartFileName}, {_options.EndFileName})");
        _logger.Info($"Munkamappa: {Path.GetDirectoryName(_inboxDirectory)} | forrásfájl: " +
                     (_moveSourceEnabled ? "ÁTHELYEZÉS (törlés a forrásból)" : "érintetlen marad (másolás)") +
                     $" | feldolgozott fájlok: {(_options.ArchiveProcessedFiles ? "archiválás" : "törlés az inboxból")}");
        _logger.Info($"Időszakos ellenőrzés: {_options.PollInterval.TotalSeconds:0.#} mp. Megjegyzés: ha a CALYPSO ennél gyorsabban " +
                     "írja felül a fájlt, a köztes események elveszhetnek.");

        EnsureWorkDirectories();
        RecoverInterruptedOperations();

        while (!ct.IsCancellationRequested)
        {
            EnsureWatcher();
            try
            {
                await ScanOnceAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Váratlan hiba: naplózzuk, és a következő ciklusban újrapróbáljuk – a figyelés nem áll le.
                _logger.Error("Váratlan hiba a fájlfeldolgozás során.", ex);
            }

            var delay = _rescanSoon
                ? TimeSpan.FromTicks(Math.Max(MinRescanDelay.Ticks, Math.Min(_options.StabilityDelay.Ticks, _options.PollInterval.Ticks)))
                : _options.PollInterval;

            try
            {
                await _signal.WaitAsync(delay, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.Info("CALYPSO figyelés leállt.");
    }

    /// <summary>Az utolsó sikeresen lefutott ellenőrzési kör ideje (állapotkijelzéshez). Null: még nem futott.</summary>
    public DateTimeOffset? LastScanCompletedAt { get; private set; }

    /// <summary>Igaz, ha a figyelt mappa jelenleg elérhető.</summary>
    public bool WatchDirectoryAvailable => Directory.Exists(_watchDirectory);

    /// <summary>Egyetlen ellenőrzési kör: forrásfájlok rögzítése, majd az inbox feldolgozása. (Tesztekhez is.)</summary>
    public async Task ScanOnceAsync(CancellationToken ct = default)
    {
        EnsureWorkDirectories();
        _rescanSoon = false;

        // A régebben módosított fájlt rögzítjük előbb (pl. ZARAS 10:15 a START 10:16 előtt).
        foreach (var source in _sources.OrderBy(s => SafeLastWriteUtc(s.FullPath)))
            await CaptureSourceAsync(source, ct);

        await ProcessInboxAsync(ct);
        LastScanCompletedAt = _time.GetUtcNow();
    }

    // =====================================================================
    // 1. FÁZIS: rögzítés
    // =====================================================================

    private async Task CaptureSourceAsync(TrackedSource source, CancellationToken ct)
    {
        var info = new FileInfo(source.FullPath);
        if (!info.Exists)
        {
            source.LastSeen = null;
            return;
        }

        var stamp = FileStamp.From(info);
        if (source.LastSeen == stamp) return;      // nincs változás az utolsó döntés óta

        var nowUtc = _time.GetUtcNow().UtcDateTime;
        if (nowUtc - stamp.LastWriteUtc < _options.StabilityDelay)
        {
            _rescanSoon = true;                    // épp most írták: kicsit később nézzük meg
            return;
        }

        // Stabilitás: a méret és a módosítási idő ne változzon a várakozás alatt.
        if (_options.StabilityDelay > TimeSpan.Zero)
            await Task.Delay(_options.StabilityDelay, ct);

        info.Refresh();
        if (!info.Exists || FileStamp.From(info) != stamp)
        {
            _rescanSoon = true;
            return;
        }

        var bytes = TryReadWithoutBlockingWriters(source.FullPath);
        if (bytes is null)
        {
            _rescanSoon = true;
            return;
        }

        // Olvasás közben sem változhatott (különben félig régi, félig új tartalmat kaphattunk volna).
        info.Refresh();
        if (!info.Exists || FileStamp.From(info) != stamp || bytes.Length != stamp.Length)
        {
            _rescanSoon = true;
            return;
        }

        if (IsBlank(bytes))
        {
            if (source.LastCapturedHash != EmptyContentMarker)
                _logger.Debug($"{source.FileName} üres (a CALYPSO kiürítette, vagy még nem írt bele).");
            source.LastCapturedHash = EmptyContentMarker;
            source.LastSeen = stamp;
            return;
        }

        var hash = ComputeHash(bytes);
        if (hash == source.LastCapturedHash)
        {
            source.LastSeen = stamp;               // csak "megérintették", a tartalom azonos
            return;
        }

        var parsed = _parser.Parse(bytes);
        if (parsed.Errors.Count > 0 && nowUtc - stamp.LastWriteUtc < _options.IncompleteContentGracePeriod)
        {
            // Lehet, hogy a CALYPSO még ír (félig kiírt sor). Várunk, LastSeen-t nem állítjuk → újraolvassuk.
            if (source.PendingInvalidHash != hash)
                _logger.Debug($"{source.FileName} formailag hiányos, várakozás a teljes kiírásra: {parsed.Errors[0]}");
            source.PendingInvalidHash = hash;
            return;
        }

        var detectedAt = _time.GetLocalNow().DateTime;
        var sourceLastWrite = stamp.LastWriteUtc.ToLocalTime();

        if (_moveSourceEnabled && !source.MoveDenied && TryMoveSourceIntoInbox(source, detectedAt, out var movedHash))
        {
            source.LastCapturedHash = movedHash;
            source.LastSeen = null;                // a forrásfájl már nincs ott
        }
        else
        {
            var name = new InboxFileName(sourceLastWrite, detectedAt, source.EventType, hash);
            if (IsAlreadyCaptured(name))
                _logger.Debug($"{source.FileName} tartalma már korábban rögzítve (pl. újraindítás előtt) – kihagyva.");
            else
                WriteInboxFile(name, bytes);
            source.LastCapturedHash = hash;
            source.LastSeen = stamp;
        }

        source.PendingInvalidHash = null;
        _logger.Debug($"{source.FileName} rögzítve ({parsed.Records.Count} sor, módosítva: {sourceLastWrite:yyyy.MM.dd HH:mm:ss}).");
    }

    /// <summary>
    /// Olvasás úgy, hogy a CALYPSO közben írhasson/törölhessen (nem zároljuk ki). Zárolt, épp
    /// eltűnt vagy elérhetetlen fájlnál null-t ad – ilyenkor később újrapróbáljuk.
    /// </summary>
    private byte[]? TryReadWithoutBlockingWriters(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, FileOptions.SequentialScan);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Debug($"{Path.GetFileName(path)} most nem olvasható ({ex.GetType().Name}: {ex.Message}); újrapróbálás.");
            return null;
        }
    }

    /// <summary>
    /// MoveSource mód: a forrásfájl atomi áthelyezése az inboxba. Amit áthelyeztünk, azt dolgozzuk fel
    /// (ha a CALYPSO közben új tartalmat írt, akkor azt) – így a beolvasás és a törlés között nem vész el adat.
    /// </summary>
    private bool TryMoveSourceIntoInbox(TrackedSource source, DateTime detectedAt, out string hash)
    {
        hash = string.Empty;
        var temp = Path.Combine(_inboxDirectory, $".moving_{source.EventType}_{Guid.NewGuid():N}.tmp");
        try
        {
            File.Move(source.FullPath, temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            source.MoveDenied = true;
            _logger.Warn($"{source.FileName} nem helyezhető át ({ex.Message}). A CALYPSO valószínűleg nem engedi; " +
                         "ezentúl csak másoljuk ezt a fájlt.");
            return false;
        }

        FinalizeMovedFile(temp, source.EventType, detectedAt, out hash);
        return true;
    }

    private void FinalizeMovedFile(string tempPath, MeasurementEventType type, DateTime detectedAt, out string hash)
    {
        var bytes = File.ReadAllBytes(tempPath);
        hash = ComputeHash(bytes);
        var name = new InboxFileName(File.GetLastWriteTime(tempPath), detectedAt, type, hash);
        var target = Path.Combine(_inboxDirectory, name.FileName);
        if (File.Exists(target)) File.Delete(tempPath);
        else File.Move(tempPath, target);
    }

    /// <summary>
    /// Tartós (újraindítást is túlélő) fájlszintű duplikációszűrés: ugyanaz a forrás-pillanatkép
    /// (azonos módosítási idő + típus + tartalom-hash) szerepel-e már az inboxban, archívumban vagy a hibák között.
    /// </summary>
    private bool IsAlreadyCaptured(InboxFileName name)
    {
        var prefix = name.FileName.Split('_')[0];
        var pattern = $"{prefix}_*_{name.EventType}_{name.ContentHash}.txt";
        var dayArchive = Path.Combine(_archiveDirectory, name.SourceLastWriteTime.ToString("yyyy-MM-dd"));

        return Directory.EnumerateFiles(_inboxDirectory, pattern).Any()
               || (Directory.Exists(dayArchive) && Directory.EnumerateFiles(dayArchive, pattern).Any())
               || Directory.EnumerateFiles(_errorDirectory, pattern).Any();
    }

    /// <summary>Tartós, atomi írás: ideiglenes fájl → lemezre ürítés (flush) → átnevezés.</summary>
    private void WriteInboxFile(InboxFileName name, byte[] bytes)
    {
        var target = Path.Combine(_inboxDirectory, name.FileName);
        if (File.Exists(target)) return;           // ugyanez a pillanatkép már rögzítve

        var temp = target + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, target, overwrite: true);
    }

    // =====================================================================
    // 2. FÁZIS: feldolgozás
    // =====================================================================

    private async Task ProcessInboxAsync(CancellationToken ct)
    {
        if (_time.GetUtcNow().UtcDateTime < _inboxRetryAtUtc) return;

        var files = Directory.GetFiles(_inboxDirectory, "*.txt")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)   // név = időrend
            .ToList();

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (!await ProcessInboxFileAsync(file, ct))
                return;   // hiba: a sorrend megőrzése miatt a többit sem dolgozzuk fel most
        }
    }

    /// <returns>false, ha a feldolgozást később újra kell próbálni.</returns>
    private async Task<bool> ProcessInboxFileAsync(string file, CancellationToken ct)
    {
        var fileName = Path.GetFileName(file);
        if (!InboxFileName.TryParse(fileName, out var meta) || meta is null)
        {
            MoveToErrors(file, [$"Ismeretlen inbox-fájlnév: {fileName}"]);
            return true;
        }

        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(file, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"Inbox-fájl nem olvasható: {fileName}. Újrapróbálás később.", ex);
            ScheduleRetry();
            return false;
        }

        var parsed = _parser.Parse(bytes);
        var sourceFile = meta.EventType == MeasurementEventType.Start ? _options.StartFileName : _options.EndFileName;

        if (parsed.Records.Count > 0)
        {
            var snapshot = new CalypsoFileSnapshot(meta.EventType, sourceFile, meta.SourceLastWriteTime, meta.DetectedAt, parsed.Records);
            try
            {
                var result = await _ingest(snapshot, ct);
                LogOutcomes(result);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Pl. adatbázis nem elérhető / zárolt. A fájl az inboxban MARAD, semmi sem vész el.
                _logger.Error($"Nem sikerült eltárolni: {sourceFile} ({fileName}). A fájl megmarad, " +
                              $"újrapróbálás {_options.RetryDelay.TotalSeconds:0} mp múlva.", ex);
                ScheduleRetry();
                return false;
            }
        }

        // Csak SIKERES tárolás után: archiválás / törlés.
        try
        {
            if (parsed.Errors.Count > 0)
            {
                _logger.Error($"{sourceFile}: {parsed.Errors.Count} hibás sor (a fájl az errors/ mappába került): " +
                              string.Join("; ", parsed.Errors));
                MoveToErrors(file, parsed.Errors.Select(e => e.ToString()));
            }
            else if (_options.ArchiveProcessedFiles)
            {
                MoveToArchive(file, meta);
            }
            else
            {
                File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Az adat már el van tárolva; a fájl az inboxban marad, a következő kör duplikátumként kezeli.
            _logger.Warn($"A feldolgozott fájl ({fileName}) nem archiválható/törölhető most.", ex);
        }

        return true;
    }

    private void LogOutcomes(IngestionResult result)
    {
        foreach (var o in result.Outcomes)
        {
            var what = $"{(o.EventType == MeasurementEventType.Start ? "START" : "ZARAS")} DMC={o.Record.DmcId} gép={o.Record.MachineId} " +
                       $"{o.EventTime:yyyy.MM.dd HH:mm:ss}{(o.IsDateUncertain ? " (BIZONYTALAN DÁTUM)" : "")}";
            var uid = o.MeasurementId is { } id ? MeasurementDto.FormatUniqueId(id) : "-";

            switch (o.Outcome)
            {
                case EventMatchOutcome.NewMeasurementStarted:
                    _logger.Info($"{what} → új mérés {uid}");
                    break;
                case EventMatchOutcome.EndMatchedToStart:
                    _logger.Info($"{what} → lezárva {uid}, ciklusidő: {DurationFormat.Format(o.ActualCycleTime)}");
                    break;
                case EventMatchOutcome.StartMatchedToEarlierEnd:
                    _logger.Warn($"{what} → sorrenden kívül, a korábbi ZARAS-hoz párosítva {uid}, ciklusidő: {DurationFormat.Format(o.ActualCycleTime)}");
                    break;
                case EventMatchOutcome.OrphanEndRecorded:
                    _logger.Warn($"{what} → nincs hozzá START, pár nélküli rekord {uid}. {o.Note}");
                    break;
                case EventMatchOutcome.Duplicate:
                    _logger.Info($"{what} → duplikátum, kihagyva. {o.Note}");
                    break;
                default:
                    _logger.Error($"{what} → ELUTASÍTVA: {o.Note}");
                    break;
            }

            if (o.IsDateUncertain && o.Outcome != EventMatchOutcome.Duplicate)
                _logger.Warn($"A fájlban szereplő idő ({o.Record.Time:HH\\:mm\\:ss}) jelentősen eltér a fájl módosítási idejétől – a dátum nem megbízható.");
        }
    }

    private void MoveToArchive(string file, InboxFileName meta)
    {
        var dayDirectory = Path.Combine(_archiveDirectory, meta.SourceLastWriteTime.ToString("yyyy-MM-dd"));
        Directory.CreateDirectory(dayDirectory);
        File.Move(file, Path.Combine(dayDirectory, Path.GetFileName(file)), overwrite: true);
    }

    private void MoveToErrors(string file, IEnumerable<string> reasons)
    {
        var target = Path.Combine(_errorDirectory, Path.GetFileName(file));
        File.Move(file, target, overwrite: true);
        File.WriteAllLines(target + ".errors.log", reasons);
    }

    private void ScheduleRetry() => _inboxRetryAtUtc = _time.GetUtcNow().UtcDateTime + _options.RetryDelay;

    // =====================================================================
    // Infrastruktúra: könyvtárak, FileSystemWatcher, helyreállítás
    // =====================================================================

    private void EnsureWorkDirectories()
    {
        Directory.CreateDirectory(_inboxDirectory);
        Directory.CreateDirectory(_archiveDirectory);
        Directory.CreateDirectory(_errorDirectory);
    }

    /// <summary>Összeomlás utáni helyreállítás: félbemaradt írások törlése, félbemaradt áthelyezések befejezése.</summary>
    private void RecoverInterruptedOperations()
    {
        foreach (var partial in Directory.GetFiles(_inboxDirectory, "*.txt.tmp"))
        {
            _logger.Warn($"Félbemaradt inbox-írás törölve: {Path.GetFileName(partial)} (a forrásfájlból újra beolvassuk).");
            File.Delete(partial);
        }

        foreach (var moving in Directory.GetFiles(_inboxDirectory, ".moving_*.tmp"))
        {
            var parts = Path.GetFileName(moving).Split('_');
            if (parts.Length >= 3 && Enum.TryParse<MeasurementEventType>(parts[1], out var type))
            {
                FinalizeMovedFile(moving, type, _time.GetLocalNow().DateTime, out _);
                _logger.Warn($"Félbemaradt áthelyezés befejezve: {Path.GetFileName(moving)}.");
            }
        }
    }

    private void EnsureWatcher()
    {
        if (_watcherFailed)
        {
            _watcherFailed = false;
            _watcher?.Dispose();
            _watcher = null;
        }

        if (_watcher is not null) return;

        if (!Directory.Exists(_watchDirectory))
        {
            if (!_missingDirectoryLogged)
                _logger.Warn($"A figyelt mappa nem létezik vagy nem elérhető: {_watchDirectory}. Időszakos ellenőrzéssel várunk rá.");
            _missingDirectoryLogged = true;
            return;
        }
        _missingDirectoryLogged = false;

        try
        {
            var watcher = new FileSystemWatcher(_watchDirectory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                InternalBufferSize = 64 * 1024
            };
            watcher.Created += OnFileSystemEvent;
            watcher.Changed += OnFileSystemEvent;
            watcher.Renamed += OnFileSystemEvent;
            watcher.Deleted += OnFileSystemEvent;
            watcher.Error += OnWatcherError;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
            _logger.Debug("FileSystemWatcher elindult.");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            _logger.Warn("A FileSystemWatcher nem indítható; csak időszakos ellenőrzés fut.", ex);
        }
    }

    private void OnFileSystemEvent(object sender, FileSystemEventArgs e)
    {
        if (_sources.Any(s => string.Equals(s.FileName, e.Name, StringComparison.OrdinalIgnoreCase)))
            Signal();
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        // Pl. belső puffer túlcsordulás vagy a hálózati mappa megszakadt: újraindítjuk, és azonnal ellenőrzünk.
        _logger.Warn("FileSystemWatcher hiba – újraindítás, értesítések kimaradhattak (az időszakos ellenőrzés pótolja).", e.GetException());
        _watcherFailed = true;
        Signal();
    }

    private void Signal()
    {
        try { _signal.Release(); }
        catch (SemaphoreFullException) { /* már jelezve van */ }
    }

    private static DateTime SafeLastWriteUtc(string path)
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MaxValue; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.MaxValue; }
    }

    private static bool IsBlank(byte[] bytes)
    {
        foreach (var b in bytes)
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0xEF or 0xBB or 0xBF or 0))
                return false;
        return true;
    }

    private static string ComputeHash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes), 0, 8).ToLowerInvariant();

    public void Dispose()
    {
        _watcher?.Dispose();
        _signal.Dispose();
    }

    /// <summary>Egy figyelt forrásfájl memóriabeli állapota.</summary>
    private sealed class TrackedSource(MeasurementEventType eventType, string fileName, string fullPath)
    {
        public MeasurementEventType EventType { get; } = eventType;
        public string FileName { get; } = fileName;
        public string FullPath { get; } = fullPath;
        public FileStamp? LastSeen { get; set; }
        public string? LastCapturedHash { get; set; }
        public string? PendingInvalidHash { get; set; }
        public bool MoveDenied { get; set; }
    }

    /// <summary>Méret + módosítási idő: a "változott-e a fájl" olcsó ellenőrzéséhez.</summary>
    private readonly record struct FileStamp(long Length, DateTime LastWriteUtc)
    {
        public static FileStamp From(FileInfo info) => new(info.Length, info.LastWriteTimeUtc);
    }
}
