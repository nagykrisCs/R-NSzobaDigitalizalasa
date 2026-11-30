namespace ZeissMeasurementTracking.ConsoleApp.Menu;

/// <summary>
/// Egy menüpont absztrakt ősosztálya ("Command" tervezési minta).
///
/// OOP – ABSZTRAKCIÓ + POLIMORFIZMUS: a főmenü csak MenuCommand-okat lát. Nem tartalmaz
/// switch-case-t az egyes menüpontokra; egyszerűen meghívja a kiválasztott parancs
/// ExecuteAsync metódusát, és futásidőben a konkrét leszármazott kódja fut le.
/// Új menüpont = új osztály + egy sor regisztráció a Program.cs-ben.
/// </summary>
public abstract class MenuCommand
{
    /// <summary>A billentyű, amellyel a parancs kiválasztható (pl. "1").</summary>
    public abstract string Key { get; }

    /// <summary>A menüben megjelenő szöveg.</summary>
    public abstract string Title { get; }

    public abstract Task ExecuteAsync(CancellationToken ct);
}
