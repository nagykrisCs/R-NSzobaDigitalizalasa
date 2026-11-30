using ZeissMeasurementTracking.Application.Services;

namespace ZeissMeasurementTracking.ConsoleApp.Menu;

/// <summary>
/// A méréskezelő szolgáltatást használó parancsok közös őse.
/// OOP – ÖRÖKLŐDÉS: a szolgáltatás tárolása és az azonosító-bekérés egyszer van megírva.
/// Öröklési lánc: MenuCommand → MeasurementCommandBase → konkrét parancs.
/// </summary>
public abstract class MeasurementCommandBase : MenuCommand
{
    /// <summary>protected: a leszármazottak elérik, a külvilág nem.</summary>
    protected IMeasurementService Service { get; }

    protected MeasurementCommandBase(IMeasurementService service) => Service = service;

    /// <summary>Azonosító bekérése; elfogadja a "12" és az "UID-0012" alakot is.</summary>
    protected static int ReadMeasurementId()
    {
        while (true)
        {
            var text = UI.ConsoleInput.ReadRequired("Mérés azonosítója (pl. 3 vagy UID-0003)");
            var digits = text.StartsWith("UID-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
            if (int.TryParse(digits, out var id) && id > 0) return id;
            UI.ConsoleOutput.Warning("Érvénytelen azonosító.");
        }
    }
}
