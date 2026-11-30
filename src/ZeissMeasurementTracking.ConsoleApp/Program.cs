using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application;
using ZeissMeasurementTracking.ConsoleApp.Menu;
using ZeissMeasurementTracking.ConsoleApp.Menu.Commands;
using ZeissMeasurementTracking.Infrastructure;

// ---------------------------------------------------------------------------
// Composition Root: az EGYETLEN hely, ahol a rétegek "összedrótozódnak".
// Az onion architektúrában csak a legkülső réteg (itt a konzol) ismer minden réteget;
// a belső rétegek csak interfészeken keresztül beszélnek egymással.
// ---------------------------------------------------------------------------

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var connectionString = configuration.GetConnectionString("MeasurementDb")
    ?? throw new InvalidOperationException("Hiányzik a 'MeasurementDb' kapcsolati sztring az appsettings.json-ból.");

var services = new ServiceCollection()
    .AddApplication()
    .AddInfrastructure(connectionString);

// Menüpontok regisztrálása: mindegyik MenuCommand-ként, így a főmenü egy listában kapja meg őket.
services.AddScoped<MenuCommand, CreateMeasurementCommand>();
services.AddScoped<MenuCommand, RecordTimestampCommand>();
services.AddScoped<MenuCommand, FindByIdCommand>();
services.AddScoped<MenuCommand, FindByDmcCommand>();
services.AddScoped<MenuCommand, ListAllCommand>();
services.AddScoped<MenuCommand, LeadTimeSummaryCommand>();
services.AddScoped<MenuCommand, ImportFileCommand>();
services.AddScoped<MenuCommand, LoadSampleDataCommand>();
services.AddSingleton<MainMenu>();

await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateScopes = true,      // fejlesztés közben kiszűri a hibás élettartam-beállításokat
    ValidateOnBuild = true
});

await provider.InitializeDatabaseAsync();
await provider.GetRequiredService<MainMenu>().RunAsync();
