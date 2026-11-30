using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>5 – Az összes mérés táblázatos listája.</summary>
public sealed class ListAllCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "5";
    public override string Title => "Összes mérés listázása";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        ConsoleOutput.PrintTable(await Service.GetAllAsync(ct));
    }
}
