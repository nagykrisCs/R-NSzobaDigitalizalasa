namespace ZeissMeasurementTracking.Application.Options;

/// <summary>A hátralévő idő becslésének beállításai.</summary>
public sealed class EstimationOptions
{
    /// <summary>
    /// Reguláris kifejezés, amely a DMC-ből kiemeli az alkatrésztípust ("part") – a ciklusidő ezen
    /// alkatrésztípusra (nem az egyedi darabra!) átlagolható. A kifejezésben kell egy "part" nevű csoport.
    ///
    /// FELTÉTELEZÉS, ELLENŐRIZENDŐ: a DMC első 10 számjegye a cikkszám (Bosch-cikkszám formátum).
    /// Ha a DMC felépítése más, csak ezt a mintát kell módosítani.
    /// Ha a minta nem illeszkedik, a teljes DMC lesz a kulcs (így csak ugyanannak a darabnak a korábbi mérése segít).
    /// </summary>
    public string PartKeyPattern { get; init; } = @"^(?<part>\d{10})";

    /// <summary>Legalább ennyi minta kell egy becsléshez (különben a következő, általánosabb szintet nézzük).</summary>
    public int MinSamples { get; init; } = 3;

    /// <summary>A saját előzményekből ennyi időre visszamenőleg számolunk.</summary>
    public TimeSpan HistoryWindow { get; init; } = TimeSpan.FromDays(90);

    /// <summary>"Túllépés" jelzés, ha az eltelt idő ennyivel (arány) meghaladja a várható időt. 0,15 = 15%.</summary>
    public double OverdueTolerance { get; init; } = 0.15;
}

/// <summary>Egy mérőgép helye a mérőszoba-térképen (rácspozíció, 1-től számozva).</summary>
public sealed class MachineLayout
{
    public string MachineId { get; init; } = string.Empty;
    public string? Name { get; init; }
    public int Column { get; init; }
    public int Row { get; init; }
}

/// <summary>A mérőszoba elrendezése. Az itt nem szereplő, de adatokban megjelenő gépek automatikusan a végére kerülnek.</summary>
public sealed class RoomLayoutOptions
{
    public string Title { get; init; } = "QMM7 mérőszoba";
    public List<MachineLayout> Machines { get; init; } = [];

    /// <summary>Ennyi ideje lezárt mérést még "utolsó mérésként" mutatunk a gépnél.</summary>
    public TimeSpan ActivityWindow { get; init; } = TimeSpan.FromDays(2);
}
