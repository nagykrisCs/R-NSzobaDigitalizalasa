namespace ZeissMeasurementTracking.Domain.Common;

/// <summary>
/// Minden perzisztált entitás közös absztrakt ősosztálya.
///
/// OOP – ÖRÖKLŐDÉS: az azonosító és az egyenlőségvizsgálat logikáját egyszer írjuk meg,
/// minden entitás (most a Measurement, később pl. Machine, MeasurementEvent) örökli.
/// Az osztály absztrakt, mert önmagában nem jelent semmit – csak leszármazottja példányosítható.
/// </summary>
public abstract class Entity
{
    /// <summary>
    /// Elsődleges kulcs. A setter protected: csak az entitás (és az EF Core) állíthatja,
    /// a külvilág nem írhatja át – ez az EGYSÉGBEZÁRÁS.
    /// </summary>
    public int Id { get; protected set; }

    /// <summary>
    /// Azonosító kiosztása olyan tárolóknak, amelyek maguk generálják az Id-t (pl. a JSON-fájl
    /// alapú tároló). Az EF Core ezt nem használja. Csak EGYSZER hívható, így a már kiosztott
    /// azonosító nem írható át – az egységbezárás így is megmarad.
    /// </summary>
    public void AssignId(int id)
    {
        if (!IsTransient)
            throw new InvalidOperationException($"Az entitásnak már van azonosítója ({Id}).");
        if (id <= 0)
            throw new ArgumentOutOfRangeException(nameof(id), id, "Az azonosítónak pozitívnak kell lennie.");
        Id = id;
    }

    /// <summary>Igaz, ha az entitás még nincs elmentve (az adatbázis még nem adott neki Id-t).</summary>
    public bool IsTransient => Id == 0;

    /// <summary>
    /// Két entitás akkor azonos, ha azonos típusúak és azonos az azonosítójuk.
    /// (POLIMORFIZMUS: az Object.Equals felüldefiniálása.)
    /// </summary>
    public override bool Equals(object? obj)
    {
        if (obj is not Entity other) return false;
        if (ReferenceEquals(this, other)) return true;
        if (GetType() != other.GetType()) return false;
        // Két még el nem mentett entitás csak akkor egyenlő, ha ugyanaz a példány.
        if (IsTransient || other.IsTransient) return false;
        return Id == other.Id;
    }

    public override int GetHashCode() =>
        IsTransient ? base.GetHashCode() : HashCode.Combine(GetType(), Id);
}
