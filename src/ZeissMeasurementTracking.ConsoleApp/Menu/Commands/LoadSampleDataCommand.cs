using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>8 – Fiktív tesztrekordok betöltése.</summary>
public sealed class LoadSampleDataCommand(SampleDataService sampleData) : MenuCommand
{
    public override string Key => "8";
    public override string Title => "Fiktív tesztadatok betöltése";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var count = await sampleData.LoadSampleDataAsync(ct);
        ConsoleOutput.Success($"{count} fiktív mérés betöltve. (Listázás: 5. menüpont)");
    }
}
