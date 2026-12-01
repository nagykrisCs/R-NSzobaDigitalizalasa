using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZeissMeasurementTracking.Infrastructure.Persistence;

public sealed class JsonStoreOptions
{
    public string FilePath { get; init; } = "data/measurements.json";
}

/// <summary>
/// NuGet-mentes tartalék tároló egyetlen JSON-fájlban – arra az időszakra, amíg az EF Core / SQLite
/// csomagok nem tölthetők le (proxy). PROTOTÍPUS: néhány tízezer rekordig megfelelő; a cél továbbra is
/// SQL Server (Power BI-hoz).
///
/// Tartósság: minden mentés ideiglenes fájlba ír, lemezre üríti, majd atomi cserével (File.Replace)
/// lecseréli a régit, és megtart egy .bak másolatot. Áramszünet esetén vagy a régi, vagy az új
/// állapot marad meg – félkész fájl nem.
/// </summary>
public sealed class JsonFileDatabase
{
    internal static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;
    private readonly object _lock = new();
    private JsonStoreDocument _committed;

    public JsonFileDatabase(JsonStoreOptions options)
    {
        _path = Path.GetFullPath(options.FilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _committed = Load();
    }

    public string FilePath => _path;

    /// <summary>Új munkamenet (unit of work) a jelenlegi állapot másolatán.</summary>
    public JsonStoreSession OpenSession()
    {
        lock (_lock) return new JsonStoreSession(this, _committed);
    }

    /// <returns>Az új (mentett) változat száma.</returns>
    internal long Commit(JsonStoreDocument document, long expectedRevision)
    {
        lock (_lock)
        {
            if (_committed.Revision != expectedRevision)
                throw new InvalidOperationException("Az adatokat közben egy másik munkamenet módosította; újrapróbálás szükséges.");

            var next = document with { Revision = expectedRevision + 1 };
            var temp = _path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, next, SerializerOptions);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_path)) File.Replace(temp, _path, _path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temp, _path);

            _committed = next;
            return next.Revision;
        }
    }

    private JsonStoreDocument Load()
    {
        if (!File.Exists(_path)) return JsonStoreDocument.Empty();

        using var stream = File.OpenRead(_path);
        var document = JsonSerializer.Deserialize<JsonStoreDocument>(stream, SerializerOptions)
                       ?? throw new InvalidDataException($"Üres vagy hibás adatfájl: {_path}");

        if (document.SchemaVersion != JsonStoreDocument.CurrentSchemaVersion)
            throw new InvalidDataException($"Nem támogatott adatfájl-verzió ({document.SchemaVersion}): {_path}");

        return document;
    }
}
