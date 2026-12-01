using System.Security.Cryptography;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Common;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.Infrastructure.Calypso;

/// <summary>
/// A feldolgozás "bemenete": egy pillanatkép eltárolása. A host (konzol / watcher) adja meg, hogy
/// pontosan hogyan – pl. minden híváshoz új DI-scope-ot (és tároló-munkamenetet) nyit. Ha kivételt dob,
/// a fájl az inboxban marad, és később újrapróbáljuk.
/// </summary>
public delegate Task<IngestionResult> IngestSnapshotAsync(CalypsoFileSnapshot snapshot, CancellationToken ct);

/// <summary>
/// A CALYPSO START/END fájlok figyelése és biztonságos feldolgozása.
///
/// Fájlok: alapértelmezés szerint DMC-nként egy-egy: {DMC}start.txt és {DMC}end.txt (a mappa összes ilyen
/// fájlját figyeljük). Beállítással a régi, két fix nevű fájl (START.txt / ZARAS.txt) is kezelhető.
///
/// KÉT FÁZIS, szándékosan szétválasztva:
///
///  1. RÖGZÍTÉS (capture) – minél gyorsabban, mert a fájl felülíródhat (pl. ugyanannak a DMC-nek az újramérésekor):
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
/// Duplikáció elleni védelem: a rögzítési napló (captured.log – melyik fájlváltozatot rögzítettük már;
/// újraindítás után is) és az adatbázis (egyedi index az eseményeken).
///
/// KORLÁT (őszintén): a FileSystemWatcher NEM garantálja, hogy minden változásról értesítést kapunk
/// (puffer-túlcsordulás, hálózati meghajtó), ezért van időszakos ellenőrzés is. Ha viszont a CALYPSO
/// gyorsabban írja felül a fájlt, mint ahogy beolvassuk (két írás egy ellenőrzési perióduson belül),
/// a köztes tartalom elveszhet. Ezt az alkalmazás csak utólag tudja jelezni (pl. EndMissing jelzés,
/// ha egy START után nem jött ZARAS).
/// </summary>
public sealed class CalypsoFileMonitor : IDisposable
{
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
    private readonly CaptureLedger _ledger;
    private readonly bool _moveSourceEnabled;
    private bool _moveDenied;

    /// <summary>Formailag hiányos fájlok (útvonal → tartalom-hash), hogy csak egyszer naplózzuk őket.</summary>
    private readonly Dictionary<string, string> _pendingInvalid = new(StringComparer.OrdinalIgnoreCase);
    private bool _ledgerCompacted;
    private bool _oldFilesLogged;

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

        _ledger = new CaptureLedger(Path.Combine(work, "captured.log"));

        _moveSourceEnabled = options.SourceFileHandling == SourceFileHandling.MoveSource && options.AllowSourceFileRemoval;
        if (options.SourceFileHandling == SourceFileHandling.MoveSource && !options.AllowSourceFileRemoval)
            _logger.Warn("SourceFileHandling = MoveSource, de AllowSourceFileRemoval = false → a forrásfájlokat NEM helyezzük át, csak másoljuk.");
    }

    /// <summary>Folyamatos figyelés a leállításig (Ctrl+C / CancellationToken).</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        _logger.Info($"CALYPSO figyelés indul. Forrás: {_watchDirectory} " +
                     (_options.DmcInFileName ? $"(*{_options.StartFileSuffix}, *{_options.EndFileSuffix})" : $"({_options.StartFileSuffix}, {_options.EndFileSuffix})"));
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

        var sources = ListSourceFiles();
        if (sources is not null)
        {
            // A régebben módosított fájlt rögzítjük előbb (pl. egy END 10:15-kor a következő START 10:16 előtt).
            foreach (var source in sources.OrderBy(s => s.Info.LastWriteTimeUtc))
                await CaptureAsync(source, ct);

            if (!_ledgerCompacted)
            {
                // Csak SIKERES listázás után: a már nem létező fájlok bejegyzései törölhetők.
                var live = sources.Select(s => CaptureLedger.Key(s.Info.Name, s.Info.Length, s.Info.LastWriteTimeUtc)).ToHashSet();
                var removed = _ledger.Compact(live);
                if (removed > 0) _logger.Debug($"Rögzítési napló: {removed} elavult bejegyzés törölve.");
                _ledgerCompacted = true;
            }
        }

        await ProcessInboxAsync(ct);
        LastScanCompletedAt = _time.GetUtcNow();
    }

    // =====================================================================
    // 1. FÁZIS: rögzítés
    // =====================================================================

    /// <summary>Egy CALYPSO-eseményfájl a figyelt mappában.</summary>
    private sealed record SourceFile(FileInfo Info, MeasurementEventType EventType, string? DmcFromFileName);

    /// <summary>A figyelt mappa eseményfájljai; null, ha a mappa most nem listázható (pl. hálózati hiba).</summary>
    private List<SourceFile>? ListSourceFiles()
    {
        if (!Directory.Exists(_watchDirectory)) return null;
        try
        {
            // A DirectoryInfo-s listázás a méretet és a módosítási időt is visszaadja (hálózati meghajtón ez sokkal gyorsabb).
            return new DirectoryInfo(_watchDirectory)
                .EnumerateFiles()
                .Select(info => _options.Classify(info.Name) is { } c ? new SourceFile(info, c.Type, c.DmcId) : null)
                .OfType<SourceFile>()
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"A figyelt mappa most nem listázható: {_watchDirectory}", ex);
            return null;
        }
    }

    private async Task CaptureAsync(SourceFile source, CancellationToken ct)
    {
        var info = source.Info;
        var stamp = FileStamp.From(info);
        var key = CaptureLedger.Key(info.Name, stamp.Length, stamp.LastWriteUtc);
        if (_ledger.Contains(key)) return;         // ezt a változatot már rögzítettük

        var nowUtc = _time.GetUtcNow().UtcDateTime;
        if (_options.MaxFileAge > TimeSpan.Zero && nowUtc - stamp.LastWriteUtc > _options.MaxFileAge)
        {
            if (!_oldFilesLogged)
                _logger.Info($"A {_options.MaxFileAge.TotalDays:0.#} napnál régebbi eseményfájlokat nem dolgozzuk fel (CalypsoMonitor.MaxFileAge).");
            _oldFilesLogged = true;
            return;
        }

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

        var bytes = TryReadWithoutBlockingWriters(info.FullName);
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

        var age = nowUtc - stamp.LastWriteUtc;
        if (IsBlank(bytes))
        {
            // Üres fájl: lehet, hogy a CALYPSO még nem írt bele. A türelmi idő után "kész"-nek tekintjük (nincs mit feldolgozni).
            if (age >= _options.IncompleteContentGracePeriod)
            {
                _logger.Debug($"{info.Name} üres – kihagyva.");
                _ledger.Add(key);
            }
            return;
        }

        var hash = ComputeHash(bytes);
        var parsed = _parser.Parse(bytes, source.DmcFromFileName);
        if (parsed.Errors.Count > 0 && age < _options.IncompleteContentGracePeriod)
        {
            // Lehet, hogy a CALYPSO még ír (félig kiírt sor). Várunk; a napló nem kapja meg → újraolvassuk.
            if (!_pendingInvalid.TryGetValue(info.FullName, out var pending) || pending != hash)
                _logger.Debug($"{info.Name} formailag hiányos, várakozás a teljes kiírásra: {parsed.Errors[0]}");
            _pendingInvalid[info.FullName] = hash;
            return;
        }
        _pendingInvalid.Remove(info.FullName);

        var detectedAt = _time.GetLocalNow().DateTime;
        var sourceLastWrite = stamp.LastWriteUtc.ToLocalTime();

        if (!(_moveSourceEnabled && !_moveDenied && TryMoveSourceIntoInbox(source, detectedAt)))
            WriteInboxFile(new InboxFileName(sourceLastWrite, detectedAt, source.EventType, hash, info.Name), bytes);

        _ledger.Add(key);                          // csak a tartós inbox-mentés UTÁN
        _logger.Debug($"{info.Name} rögzítve ({parsed.Records.Count} sor, módosítva: {sourceLastWrite:yyyy.MM.dd HH:mm:ss}).");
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
    /// (ha közben új tartalom került bele, akkor azt) – így a beolvasás és a törlés között nem vész el adat.
    /// </summary>
    private bool TryMoveSourceIntoInbox(SourceFile source, DateTime detectedAt)
    {
        var temp = Path.Combine(_inboxDirectory, $".moving_{source.EventType}_{Guid.NewGuid():N}_{source.Info.Name}.tmp");
        try
        {
            File.Move(source.Info.FullName, temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _moveDenied = true;
            _logger.Warn($"{source.Info.Name} nem helyezhető át ({ex.Message}). Valószínűleg nincs hozzá jogosultság; " +
                         "ezentúl csak másoljuk a fájlokat.");
            return false;
        }

        FinalizeMovedFile(temp, source.EventType, source.Info.Name, detectedAt);
        return true;
    }

    private void FinalizeMovedFile(string tempPath, MeasurementEventType type, string originalFileName, DateTime detectedAt)
    {
        var bytes = File.ReadAllBytes(tempPath);
        var name = new InboxFileName(File.GetLastWriteTime(tempPath), detectedAt, type, ComputeHash(bytes), originalFileName);
        var target = Path.Combine(_inboxDirectory, name.FileName);
        if (File.Exists(target)) File.Delete(tempPath);
        else File.Move(tempPath, target);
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

        var sourceFile = meta.OriginalFileName;
        var parsed = _parser.Parse(bytes, _options.Classify(sourceFile)?.DmcId);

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
            // .moving_{típus}_{guid}_{eredeti név}.tmp
            var parts = Path.GetFileNameWithoutExtension(moving).Split('_', 4);
            if (parts.Length == 4 && Enum.TryParse<MeasurementEventType>(parts[1], out var type))
            {
                FinalizeMovedFile(moving, type, parts[3], _time.GetLocalNow().DateTime);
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
        if (e.Name is not null && _options.Classify(e.Name) is not null)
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

    /// <summary>Méret + módosítási idő: a "változott-e a fájl" olcsó ellenőrzéséhez.</summary>
    private readonly record struct FileStamp(long Length, DateTime LastWriteUtc)
    {
        public static FileStamp From(FileInfo info) => new(info.Length, info.LastWriteTimeUtc);
    }
}
