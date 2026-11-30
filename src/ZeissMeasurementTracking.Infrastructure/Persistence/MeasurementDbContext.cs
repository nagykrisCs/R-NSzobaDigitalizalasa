using Microsoft.EntityFrameworkCore;
using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.Infrastructure.Persistence;

/// <summary>
/// Az EF Core adatbázis-kontextus. NEM tartalmaz SQLite-specifikus kódot: hogy melyik
/// adatbázismotor van mögötte, azt a DependencyInjection.cs-ben a UseSqlite / UseSqlServer
/// hívás dönti el. Így a későbbi SQL Server-csere egyetlen sor.
/// </summary>
public sealed class MeasurementDbContext : DbContext
{
    public MeasurementDbContext(DbContextOptions<MeasurementDbContext> options) : base(options) { }

    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<MeasurementEvent> MeasurementEvents => Set<MeasurementEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Az összes IEntityTypeConfiguration osztályt automatikusan betölti ebből az assemblyből.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MeasurementDbContext).Assembly);
    }
}
