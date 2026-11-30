using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>7 – Mérések importálása fájlból (most: pontosvesszős CSV/TXT).</summary>
public sealed class ImportFileCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "7";
    public override string Title => "Mérések importálása fájlból (CSV/TXT)";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var path = ConsoleInput.ReadRequired("Fájl elérési útja (pl. samples/sample_import.csv)").Trim('"');
        var summary = await Service.ImportFromFileAsync(path, ct);

        ConsoleOutput.Success($"{summary.ImporterName}: {summary.ImportedCount} mérés importálva.");
        if (summary.Errors.Count > 0)
        {
            ConsoleOutput.Warning($"{summary.Errors.Count} sor nem került importálásra:");
            foreach (var error in summary.Errors) ConsoleOutput.Warning("  - " + error);
        }
    }
}
