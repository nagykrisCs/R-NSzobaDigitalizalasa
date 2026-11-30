using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Application.Abstractions;

/// <summary>
/// Az adattárolás "szerződése". Az Application réteg CSAK ezt az interfészt ismeri,
/// a konkrét megvalósítás (SQLite/EF Core, később SQL Server) az Infrastructure rétegben van.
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
    /// Az összes függőben lévő változás (új, módosított entitás) mentése egy tranzakcióban.
    /// A betöltött entitásokat a repository nyomon követi, ezért módosítás után elég ezt hívni.
    /// </summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}
