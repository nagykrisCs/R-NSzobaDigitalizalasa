using ZeissMeasurementTracking.Application.Services;
using ZeissMeasurementTracking.ConsoleApp.UI;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.ConsoleApp.Menu.Commands;

/// <summary>2 – Egy meglévő mérés egyik időbélyegének rögzítése, módosítása vagy törlése.</summary>
public sealed class RecordTimestampCommand(IMeasurementService service) : MeasurementCommandBase(service)
{
    public override string Key => "2";
    public override string Title => "Időbélyeg rögzítése / módosítása / törlése";

    public override async Task ExecuteAsync(CancellationToken ct)
    {
        ConsoleOutput.Heading(Title);
        var id = ReadMeasurementId();
        var current = await Service.GetByIdAsync(id, ct);
        if (current is null)
        {
            ConsoleOutput.Warning("Nincs ilyen mérés.");
            return;
        }
        ConsoleOutput.PrintDetails(current);

        Console.WriteLine();
        Console.WriteLine("  1 = T1 Regisztráció, 2 = T2 Érkezés, 3 = T3 Mérés kezdete, 4 = T4 Mérés vége, 5 = T5 Operátori OK");
        var type = (TimestampType)ConsoleInput.ReadInt("Melyik időbélyeg", 1, 5);
        var value = ConsoleInput.ReadOptionalTimestamp($"Új érték T{(int)type} (üres = törlés)");

        var updated = value is { } v
            ? await Service.RecordTimestampAsync(id, type, v, ct)
            : await Service.ClearTimestampAsync(id, type, ct);

        ConsoleOutput.Success("Módosítás mentve.");
        ConsoleOutput.PrintDetails(updated);
    }
}
