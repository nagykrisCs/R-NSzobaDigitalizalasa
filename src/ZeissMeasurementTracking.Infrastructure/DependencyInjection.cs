using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Infrastructure.Import;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Persistence.Repositories;

namespace ZeissMeasurementTracking.Infrastructure;

/// <summary>
/// Az Infrastructure réteg regisztrálása. EZ AZ EGYETLEN HELY, ahol eldől, hogy milyen
/// adatbázis van a rendszer mögött. SQL Server-re váltáskor:
///   1) NuGet: Microsoft.EntityFrameworkCore.SqlServer
///   2) options.UseSqlite(...) → options.UseSqlServer(...)
///   3) új kapcsolati sztring az appsettings.json-ban
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<MeasurementDbContext>(options => options.UseSqlite(connectionString));

        services.AddScoped<IMeasurementRepository, MeasurementRepository>();

        // Importerek: mindegyik IMeasurementImporter-ként kerül be; a szolgáltatás az összeset
        // megkapja (IEnumerable<IMeasurementImporter>). Új forrás = új sor itt.
        services.AddScoped<IMeasurementImporter, DelimitedTextMeasurementImporter>();

        return services;
    }

    /// <summary>
    /// Létrehozza az adatbázist és a táblákat, ha még nem léteznek.
    /// Prototípus-megoldás (EnsureCreated): sémaváltozáskor törölni kell a measurements.db fájlt.
    /// SQL Server-re váltáskor EF Core Migrations-re kell cserélni (lásd README).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<MeasurementDbContext>();
        await context.Database.EnsureCreatedAsync(ct);
    }
}
