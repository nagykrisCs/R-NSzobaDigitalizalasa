using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>3 – Mérés keresése egyedi azonosító alapján.</summary>
public sealed class FindByIdCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "3";
    public override string Title => "Mérés keresése azonosító alapján";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var result = await Service.GetByIdAsync(ReadMeasurementId(), ct);
        if (result is null) ConsoleOutput.Warning("Nincs ilyen mérés.");
        else ConsoleOutput.PrintDetails(result);
    }
}
