using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>4 – Egy alkatrész (DMC) összes mérésének listázása (ismételt mérések is).</summary>
public sealed class FindByDmcCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "4";
    public override string Title => "Mérések keresése DMC alapján";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var results = await Service.GetByDmcIdAsync(ConsoleInput.ReadRequired("DMC-azonosító"), ct);
        if (results.Count == 1) ConsoleOutput.PrintDetails(results[0]);
        else ConsoleOutput.PrintTable(results);
    }
}
