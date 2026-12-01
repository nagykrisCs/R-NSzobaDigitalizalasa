using System.Text;
using ZeissMeasurementTracking.Application;
using ZeissMeasurementTracking.Common;
using ZeissMeasurementTracking.Infrastructure;
using ZeissMeasurementTracking.Infrastructure.Configuration;
using ZeissMeasurementTracking.Infrastructure.Tests;
using ZeissMeasurementTracking.Infrastructure.Web;

// =============================================================================================
// ZEISS CALYPSO mérőszobai nyomonkövetés – belépési pont (Composition Root).
//
//   dotnet run                 webszerver + START/ZARAS figyelő → http://localhost:5080
//   dotnet run -- --selftest   a beépített tesztek futtatása (webszerver nélkül)
//
// Itt csak "összedrótozás" történik; a logika a Domain / Application / Infrastructure mappákban van.
// =============================================================================================

Console.OutputEncoding = Encoding.UTF8;

if (args.Contains(AppConstants.SelfTestArgument))
    return await SelfTestRunner.RunAsync();

var root = ContentRoot.Resolve();
Directory.SetCurrentDirectory(root);   // a beállításokban lévő relatív utak ehhez képest értendők
var settings = AppSettings.Load(Path.Combine(root, AppConstants.SettingsFileName));

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = root,
    WebRootPath = AppConstants.WebRootPath,
});
builder.WebHost.UseUrls(settings.Web.Urls);

builder.Services
    .AddApplication(settings.Ingestion, settings.Estimation, settings.Room)
    .AddInfrastructure(settings)
    .AddApiJson();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapApiEndpoints();

await app.RunAsync();
return 0;
