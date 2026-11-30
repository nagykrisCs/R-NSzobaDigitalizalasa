using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Domain.Entities;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>1 – Új mérési rekord felvétele (az időbélyegek opcionálisak).</summary>
public sealed class CreateMeasurementCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "1";
    public override string Title => "Új mérés rögzítése";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var request = new CreateMeasurementRequest(
            DmcId: ConsoleInput.ReadRequired("DMC-azonosító"),
            MachineId: ConsoleInput.ReadRequired("Gépazonosító"),
            Priority: ConsoleInput.ReadInt("Prioritás", Measurement.MinPriority, Measurement.MaxPriority),
            RegisteredAt: ConsoleInput.ReadOptionalTimestamp("T1 Regisztráció"),
            ArrivedAt: ConsoleInput.ReadOptionalTimestamp("T2 Érkezés"),
            StartedAt: ConsoleInput.ReadOptionalTimestamp("T3 Mérés kezdete"),
            FinishedAt: ConsoleInput.ReadOptionalTimestamp("T4 Mérés vége"),
            ConfirmedAt: ConsoleInput.ReadOptionalTimestamp("T5 Operátori OK"));

        var created = await Service.CreateAsync(request, ct);
        ConsoleOutput.Success($"Mentve: {created.UniqueId}");
        ConsoleOutput.PrintDetails(created);
    }
}
