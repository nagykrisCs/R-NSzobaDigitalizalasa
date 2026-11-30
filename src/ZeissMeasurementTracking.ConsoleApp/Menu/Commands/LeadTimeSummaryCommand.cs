using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;
using ZeissMeasurementTracking.Application.Common;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>6 – Átfutási és veszteségidő-összesítés szakaszonként.</summary>
public sealed class LeadTimeSummaryCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "6";
    public override string Title => "Átfutási és veszteségidő-összesítés";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var summary = await Service.GetLeadTimeSummaryAsync(ct);
        Console.WriteLine($"Mérések száma: {summary.MeasurementCount}, ebből teljes (mind az 5 időbélyeg): {summary.CompleteMeasurementCount}");
        Console.WriteLine();
        Console.WriteLine($"{"Szakasz",-6} {"Megnevezés",-38} {"Minta",5} {"Átlag",12} {"Min",12} {"Max",12}");
        Console.WriteLine(new string('-', 90));
        foreach (var s in summary.Segments)
        {
            Console.WriteLine(
                $"{s.Segment.Code,-6} {s.Segment.Name,-38} {s.SampleCount,5} " +
                $"{DurationFormat.Format(s.Average),12} {DurationFormat.Format(s.Minimum),12} {DurationFormat.Format(s.Maximum),12}");
        }
        Console.WriteLine();
        Console.WriteLine(summary.MeasurementShareOfLeadTime is { } share
            ? $"A tényleges mérési idő aránya a teljes átfutásban: {share:P1} (nem mérési idő: {1 - share:P1})"
            : "A mérési idő aránya nem számítható (nincs olyan mérés, ahol T1, T3, T4 és T5 is ismert).");
        Console.WriteLine("Megjegyzés: minden szakasz csak azokon a méréseken számolódik, ahol mindkét határoló időbélyeg ismert.");
    }
}
