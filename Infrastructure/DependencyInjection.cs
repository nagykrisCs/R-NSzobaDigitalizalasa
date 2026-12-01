using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Infrastructure.Configuration;
using ZeissMeasurementTracking.Infrastructure.Demo;
using ZeissMeasurementTracking.Infrastructure.Estimation;
using ZeissMeasurementTracking.Infrastructure.Logging;
using ZeissMeasurementTracking.Infrastructure.Persistence;
using ZeissMeasurementTracking.Infrastructure.Web;

namespace ZeissMeasurementTracking.Infrastructure;

/// <summary>
/// Az Infrastructure réteg regisztrálása: tárolás, napló, ciklusidő-adatbázis, fájlfigyelő, demo.
///
/// TÁROLÓCSERE (pl. SQL Server / EF Core) – csak itt kell módosítani: a három Application-interfész
/// (IMeasurementRepository, IMeasurementEventRepository, IUnitOfWork) új megvalósítást kap.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, AppSettings settings)
    {
        services.AddSingleton(settings);
        services.AddSingleton(settings.CycleTimeDatabase);
        services.AddSingleton<IAppLogger>(_ => new ConsoleFileLogger(settings.AppLog));

        // --- tárolás: JSON-fájl. Kérésenként (scope) egy munkamenet, ez valósítja meg mindhárom interfészt. ---
        services.AddSingleton(_ => new JsonFileDatabase(settings.Storage));
        services.AddScoped(sp => sp.GetRequiredService<JsonFileDatabase>().OpenSession());
        services.AddScoped<IMeasurementRepository>(sp => sp.GetRequiredService<JsonStoreSession>());
        services.AddScoped<IMeasurementEventRepository>(sp => sp.GetRequiredService<JsonStoreSession>());
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<JsonStoreSession>());

        // --- ciklusidő-adatbázis (CSV-export) mint ciklusidő-forrás; singleton, mert gyorsítótáraz ---
        services.AddSingleton<ICycleTimeSampleSource, CsvCycleTimeReferenceSource>();

        // --- háttérfeladatok: START/ZARAS figyelő, demo-szimulátor ---
        services.AddSingleton<CalypsoMonitorHostedService>();
        if (settings.Web.MonitorEnabled)
            services.AddHostedService(sp => sp.GetRequiredService<CalypsoMonitorHostedService>());
        if (settings.Web.Demo.Enabled)
            services.AddHostedService<DemoCalypsoSimulator>();

        return services;
    }
}
