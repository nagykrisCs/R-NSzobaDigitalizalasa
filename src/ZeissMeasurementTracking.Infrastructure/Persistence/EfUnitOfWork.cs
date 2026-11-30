using ZeissMeasurementTracking.Application.Abstractions;

namespace ZeissMeasurementTracking.Infrastructure.Persistence;

/// <summary>
/// A repository-k ugyanazt a (scoped) DbContext-et használják, ezért egyetlen SaveChanges az összes
/// változást egy tranzakcióban menti (az EF Core automatikusan tranzakcióba csomagolja).
/// </summary>
internal sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly MeasurementDbContext _context;

    public EfUnitOfWork(MeasurementDbContext context) => _context = context;

    public Task SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);
}
