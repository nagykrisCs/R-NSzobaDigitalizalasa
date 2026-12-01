using ZeissMeasurementTracking.Application.Abstractions;
using ZeissMeasurementTracking.Application.Options;
using ZeissMeasurementTracking.Application.UseCases.CalypsoIngestion;
using ZeissMeasurementTracking.Application.UseCases.Measurements;
using ZeissMeasurementTracking.Application.UseCases.RoomMap;

namespace ZeissMeasurementTracking.Application;

/// <summary>
/// Az Application réteg (használati esetek) regisztrálása. A beállításokat paraméterként kapja,
/// így nem kell tudnia, honnan jönnek (az Infrastructure olvassa be őket).
/// Az IServiceCollection a .NET része (nem NuGet-csomag).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services,
        CalypsoIngestionOptions ingestion, EstimationOptions estimation, RoomLayoutOptions room)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(ingestion);
        services.AddSingleton(estimation);
        services.AddSingleton(room);

        // Használati esetek – kérésenként (scope) új példány, saját tároló-munkamenettel.
        services.AddScoped<IMeasurementService, MeasurementService>();
        services.AddScoped<ICalypsoEventIngestionService, CalypsoEventIngestionService>();
        services.AddScoped<IRoomStatusService, RoomStatusService>();

        // Hátralévő idő becslése: a saját előzmények az egyik ciklusidő-forrás (a másikat az Infrastructure adja).
        services.AddSingleton<PartKeyResolver>();
        services.AddScoped<ICycleTimeSampleSource, HistoryCycleTimeSource>();
        return services;
    }
}
