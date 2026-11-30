using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application.Services;

namespace ZeissMeasurementTracking.Application;

/// <summary>
/// Az Application réteg szolgáltatásainak regisztrálása. Minden réteg maga mondja meg,
/// mit kell regisztrálni belőle – így a Program.cs rövid és átlátható marad.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IMeasurementService, MeasurementService>();
        services.AddScoped<SampleDataService>();
        return services;
    }
}
