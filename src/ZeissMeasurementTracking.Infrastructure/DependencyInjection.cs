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
        services.AddScoped<IMeasurementEventRepository, MeasurementEventRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();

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

        // Az EnsureCreated egy MÁR LÉTEZŐ adatbázist nem frissít. Ha a measurements.db egy korábbi
        // verzióból maradt (nincs benne a MeasurementEvents tábla / Issues oszlop), érthető hibát adunk.
        try
        {
            _ = await context.MeasurementEvents.AnyAsync(ct);
            _ = await context.Measurements.Select(m => m.Issues).FirstOrDefaultAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                "Az adatbázis sémája elavult (egy korábbi programverzió hozta létre). " +
                "Prototípusban: töröld a measurements.db fájlt, induláskor újra létrejön. " +
                "Éles környezetben erre EF Core Migrations kell (lásd README).", ex);
        }
    }
}
