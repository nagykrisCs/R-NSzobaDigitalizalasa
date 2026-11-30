using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>10 – A legutóbbi beérkezett START/ZARAS események és párosításuk eredménye.</summary>
public sealed class RecentEventsCommand(ICalypsoEventIngestionService ingestion) : MenuCommand
{
    public override string Key => "10";
    public override string Title => "Legutóbbi CALYPSO események (eseménynapló)";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var events = await ingestion.GetRecentEventsAsync(30, ct);
        if (events.Count == 0)
        {
            ConsoleOutput.Warning("Még nincs beérkezett esemény.");
            return;
        }

        Console.WriteLine($"{"#",5} {"Típus",-6} {"DMC",-36} {"Gép",-8} {"Időpont",-19} {"Eredmény",-26} Mérés");
        foreach (var e in events)
        {
            var uid = e.MeasurementId is { } id ? Application.Contracts.MeasurementDto.FormatUniqueId(id) : "-";
            Console.WriteLine($"{e.Id,5} {e.EventType,-6} {e.DmcId,-36} {e.MachineId,-8} " +
                              $"{e.EventTime:yyyy.MM.dd HH:mm:ss}{(e.IsDateUncertain ? "?" : " ")}{e.Outcome,-26} {uid}");
        }
        Console.WriteLine("('?' = a dátum kikövetkeztetett és bizonytalan)");
    }
}
