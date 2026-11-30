using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ZeissMeasurementTracking.Infrastructure.Persistence;

namespace ZeissMeasurementTracking.Tests.TestHelpers;

/// <summary>
/// Memóriabeli SQLite adatbázis tesztekhez: ugyanaz a motor, mint élesben, de fájl nélkül.
/// A kapcsolatot nyitva kell tartani, mert bezáráskor a memóriabeli adatbázis megszűnik.
/// </summary>
public sealed class SqliteTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public SqliteTestDatabase()
    {
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    /// <summary>Minden hívás új kontextust ad – így ellenőrizhető, hogy az adat tényleg az adatbázisba került.</summary>
    public MeasurementDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<MeasurementDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}
