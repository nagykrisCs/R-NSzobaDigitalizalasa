using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Configuration;
using ZeissMeasurementTracking.Infrastructure.FileSystem.Logging;

namespace ZeissMeasurementTracking.ConsoleApp.Composition;

/// <summary>
/// Az Application réteg szolgáltatásainak regisztrálása. Korábban az Application projektben volt
/// (AddApplication), de ott a Microsoft.Extensions.DependencyInjection.Abstractions NuGet-csomagot
/// igényelte. Áthelyeztük ide, a Composition Rootba, így az Application (és a Domain) NuGet-mentes.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, CalypsoSettings calypso)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IMeasurementService, MeasurementService>();
        services.AddScoped<SampleDataService>();

        // CALYPSO START/ZARAS feldolgozás
        services.AddSingleton(calypso);
        services.AddSingleton(calypso.Ingestion);
        services.AddSingleton<IAppLogger>(_ => new ConsoleFileLogger(calypso.Logging));
        services.AddScoped<ICalypsoEventIngestionService, CalypsoEventIngestionService>();
        services.AddSingleton<CalypsoMonitorRunner>();
        return services;
    }
}
