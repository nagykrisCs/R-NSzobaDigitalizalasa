using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>
/// Az adattárolás "szerződése". Az Application réteg CSAK ezt az interfészt ismeri,
/// a konkrét megvalósítás (most JSON-fájl, később SQL Server / EF Core) az Infrastructure rétegben van.
///
/// Ez az onion architektúra lényege (Dependency Inversion): a függőség befelé mutat,
/// a belső rétegek nem tudnak a külső technológiákról.
/// </summary>
public interface IMeasurementRepository
{
    Task AddAsync(Measurement measurement, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<Measurement> measurements, CancellationToken ct = default);
    Task<Measurement?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Measurement>> GetByDmcIdAsync(string dmcId, CancellationToken ct = default);
    Task<IReadOnlyList<Measurement>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Párosítási jelöltek: azonos DMC + gép, amelyeknek a StartedAt vagy FinishedAt értéke
    /// a [from, to] intervallumba esik.
    /// </summary>
    Task<IReadOnlyList<Measurement>> GetForMatchingAsync(string dmcId, string machineId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// Nyitott (elindult, de be nem fejezett) mérések egy gépen, amelyek <paramref name="startedBefore"/>
    /// előtt indultak, és még nincsenek EndMissing jelzéssel ellátva.
    /// </summary>
    /// <summary>Lezárt mérések (van StartedAt és FinishedAt), amelyek <paramref name="since"/> után fejeződtek be.</summary>
    Task<IReadOnlyList<Measurement>> GetCompletedSinceAsync(DateTime since, CancellationToken ct = default);

    /// <summary>Mérések, amelyek <paramref name="since"/> után indultak VAGY fejeződtek be (élő állapothoz).</summary>
    Task<IReadOnlyList<Measurement>> GetActiveOrRecentAsync(DateTime since, CancellationToken ct = default);

    Task<IReadOnlyList<Measurement>> GetUnflaggedOpenOnMachineAsync(string machineId, DateTime startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Az összes függőben lévő változás (új, módosított entitás) mentése egy tranzakcióban.
    /// A betöltött entitásokat a repository nyomon követi, ezért módosítás után elég ezt hívni.
    /// </summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}
