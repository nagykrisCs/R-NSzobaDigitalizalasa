using ZeissMeasurementTracking.ConsoleApp.Composition;
using ZeissMeasurementTracking.ConsoleApp.UI;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>9 – START.txt / ZARAS.txt figyelése, amíg Entert nem nyomnak.</summary>
public sealed class StartCalypsoMonitorCommand(CalypsoMonitorRunner runner) : MenuCommand
{
    public override string Key => "9";
    public override string Title => "CALYPSO START/ZARAS figyelés indítása";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        Console.WriteLine("Leállítás: Enter");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var monitorTask = runner.RunAsync(cts.Token);
        await Task.WhenAny(monitorTask, Task.Run(Console.ReadLine, CancellationToken.None));
        await cts.CancelAsync();
        await monitorTask;
    }
}
