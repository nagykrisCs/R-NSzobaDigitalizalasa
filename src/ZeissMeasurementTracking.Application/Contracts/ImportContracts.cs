namespace ZeissMeasurementTracking.Application.Contracts;

/// <summary>Egy beolvasott, még nem validált adatsor és a forrásbeli sorszáma (hibajelentéshez).</summary>
public sealed record ImportedMeasurementRow(int SourceLine, CreateMeasurementRequest Data);

/// <summary>Egy import során talált hiba, a forrásfájl sorszámával.</summary>
public sealed record ImportError(int SourceLine, string Message)
{
    public override string ToString() => $"{SourceLine}. sor: {Message}";
}

/// <summary>Egy importer beolvasási eredménye: a feldolgozható sorok és a formátumhibák.</summary>
public sealed record ImportReadResult(
    IReadOnlyList<ImportedMeasurementRow> Rows,
    IReadOnlyList<ImportError> Errors);

/// <summary>A teljes import eredménye (beolvasás + domain validáció + mentés után), sorszám szerint rendezett hibákkal.</summary>
public sealed record ImportSummary(
    string ImporterName,
    int ImportedCount,
    IReadOnlyList<ImportError> Errors);
