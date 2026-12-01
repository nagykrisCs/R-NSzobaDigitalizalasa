using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Domain.ValueObjects;

namespace ZeissMeasurementTracking.Application.UseCases.RoomMap;

/// <summary>Mire vonatkozik a becslés.</summary>
public enum EstimateBasis
{
    /// <summary>Ugyanez az alkatrésztípus ugyanezen a gépen – a legpontosabb.</summary>
    PartOnMachine = 0,

    /// <summary>Ugyanez az alkatrésztípus, bármelyik gépen.</summary>
    PartAnyMachine = 1
}

public sealed record CycleTimeEstimate(CycleTimeStatistics Statistics, string SourceName, EstimateBasis Basis);

/// <summary>
/// Várható ciklusidő becslése több forrásból. Sorrend:
///   1. alkatrész + gép:  forrásonként elsőbbség szerint (ciklusidő-adatbázis, majd saját előzmények)
///   2. csak alkatrész:   ugyanígy
/// Az első olyan találat nyer, amelyben legalább MinSamples minta van. Így ha a ciklusidő-adatbázisban
/// nincs adat egy alkatrészre, automatikusan a saját gyűjtött adatainkra esünk vissza.
///
/// Egy példány egy lekérdezéshez (pl. egy térkép-frissítéshez) készül: a mintákat egyszer tölti be.
/// </summary>
public sealed class CycleTimeEstimator
{
    private readonly IReadOnlyList<ICycleTimeSampleSource> _sources;
    private readonly EstimationOptions _options;

    // forrás → (alkatrész, gép) / alkatrész → minták
    private List<(ICycleTimeSampleSource Source, ILookup<(string, string?), TimeSpan> ByMachine, ILookup<string, TimeSpan> ByPart)>? _loaded;

    public CycleTimeEstimator(IEnumerable<ICycleTimeSampleSource> sources, EstimationOptions options)
    {
        _sources = sources.OrderBy(s => s.Priority).ToList();
        _options = options;
    }

    public async Task<CycleTimeEstimate?> EstimateAsync(string partKey, string machineId, CancellationToken ct = default)
    {
        _loaded ??= await LoadAsync(ct);

        foreach (var basis in new[] { EstimateBasis.PartOnMachine, EstimateBasis.PartAnyMachine })
        {
            foreach (var (source, byMachine, byPart) in _loaded)
            {
                var samples = basis == EstimateBasis.PartOnMachine ? byMachine[(partKey, machineId)] : byPart[partKey];
                var statistics = CycleTimeStatistics.From(samples);
                if (statistics is not null && statistics.SampleCount >= _options.MinSamples)
                    return new CycleTimeEstimate(statistics, source.Name, basis);
            }
        }

        return null;
    }

    private async Task<List<(ICycleTimeSampleSource, ILookup<(string, string?), TimeSpan>, ILookup<string, TimeSpan>)>> LoadAsync(CancellationToken ct)
    {
        var result = new List<(ICycleTimeSampleSource, ILookup<(string, string?), TimeSpan>, ILookup<string, TimeSpan>)>();
        foreach (var source in _sources)
        {
            var samples = await source.GetSamplesAsync(ct);
            result.Add((source,
                samples.Where(s => s.MachineId is not null).ToLookup(s => (s.PartKey, s.MachineId), s => s.CycleTime),
                samples.ToLookup(s => s.PartKey, s => s.CycleTime)));
        }
        return result;
    }
}
