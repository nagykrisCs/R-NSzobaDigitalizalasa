namespace ZeissMeasurementTracking.Infrastructure.Calypso;

/// <summary>
/// Tartós napló arról, mely forrásfájl-változatokat rögzítettük már (calypso-work/captured.log).
///
/// Miért kell? DMC-nként külön fájl van ({DMC}start.txt / {DMC}end.txt), és ezek a mappában maradnak.
/// Napló nélkül minden újraindításkor az összeset újra bemásolnánk. A kulcs: fájlnév + méret +
/// módosítási idő – ha ugyanazt a DMC-t újramérik és a fájl felülíródik, a kulcs megváltozik,
/// és az új tartalmat is feldolgozzuk.
///
/// Egyszerű szövegfájl, soronként egy kulcs; csak hozzáfűzünk. Induláskor (az első sikeres mappalistázás
/// után) kitakarítjuk a már nem létező fájlok sorait, így nem nő a végtelenségig.
/// Ha egy bejegyzés mégis elveszne (pl. áramszünet), az legfeljebb egy újabb rögzítést okoz, amit az
/// adatbázis duplikátumként felismer – adat nem vész el.
/// </summary>
internal sealed class CaptureLedger
{
    private readonly string _path;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private bool _loaded;

    public CaptureLedger(string path) => _path = path;

    public static string Key(string fileName, long length, DateTime lastWriteUtc) =>
        $"{fileName.ToLowerInvariant()}\t{length}\t{lastWriteUtc.Ticks}";

    public int Count => _keys.Count;

    public bool Contains(string key)
    {
        EnsureLoaded();
        return _keys.Contains(key);
    }

    public void Add(string key)
    {
        EnsureLoaded();
        if (_keys.Add(key))
            File.AppendAllText(_path, key + Environment.NewLine);
    }

    /// <summary>Csak a még létező fájlok bejegyzései maradnak meg (atomi újraírással).</summary>
    public int Compact(IReadOnlySet<string> liveKeys)
    {
        EnsureLoaded();
        var removed = _keys.RemoveWhere(k => !liveKeys.Contains(k));
        if (removed == 0) return 0;

        var temp = _path + ".tmp";
        File.WriteAllLines(temp, _keys);
        File.Move(temp, _path, overwrite: true);
        return removed;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        if (File.Exists(_path))
        {
            foreach (var line in File.ReadLines(_path))
                if (line.Length > 0) _keys.Add(line);
        }
        _loaded = true;
    }
}
