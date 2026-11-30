using ZeissMeasurementTracking.Application.Common;
using ZeissMeasurementTracking.Application.Contracts;
using ZeissMeasurementTracking.Domain.Enums;

namespace ZeissMeasurementTracking.ConsoleApp.UI;

/// <summary>Konzolos megjelenítés: színezett üzenetek, mérés részletei és táblázatos lista.</summary>
public static class ConsoleOutput
{
    public static void Success(string message) => WriteColored(message, ConsoleColor.Green);
    public static void Warning(string message) => WriteColored(message, ConsoleColor.Yellow);
    public static void Error(string message) => WriteColored(message, ConsoleColor.Red);

    public static void Heading(string title)
    {
        Console.WriteLine();
        WriteColored($"=== {title} ===", ConsoleColor.Cyan);
    }

    public static void PrintDetails(MeasurementDto m)
    {
        Heading($"{m.UniqueId} – {m.DmcId}");
        Console.WriteLine($"  Gép: {m.MachineId}   Prioritás: {m.Priority?.ToString() ?? "—"}   Állapot: {StatusText(m.Status)}");
        if (m.Issues != Domain.Enums.MeasurementIssues.None)
            Warning($"  Adatminőségi jelzések: {m.Issues}");
        Console.WriteLine();
        Console.WriteLine($"  T1 Regisztráció      : {TimestampFormat.Format(m.RegisteredAt)}");
        Console.WriteLine($"  T2 Érkezés           : {TimestampFormat.Format(m.ArrivedAt)}");
        Console.WriteLine($"  T3 Mérés kezdete     : {TimestampFormat.Format(m.StartedAt)}");
        Console.WriteLine($"  T4 Mérés vége        : {TimestampFormat.Format(m.FinishedAt)}");
        Console.WriteLine($"  T5 Operátori OK      : {TimestampFormat.Format(m.ConfirmedAt)}");
        Console.WriteLine();

        var d = m.Durations;
        Console.WriteLine($"  T1–T2 Regisztráció → érkezés    : {DurationFormat.Format(d.RegistrationToArrival)}");
        Console.WriteLine($"  T2–T3 Várakozás és előkészítés  : {DurationFormat.Format(d.WaitingAndPreparation)}");
        Console.WriteLine($"  T3–T4 Mérési ciklusidő          : {DurationFormat.Format(d.MeasurementCycle)}");
        Console.WriteLine($"  T4–T5 Operátori késleltetés     : {DurationFormat.Format(d.PostMeasurementDelay)}");
        Console.WriteLine($"  T1–T5 Teljes átfutási idő       : {DurationFormat.Format(d.TotalLeadTime)}");
        Console.WriteLine($"        ebből nem mérési idő      : {DurationFormat.Format(d.NonMeasurementTime)}");

        if (m.MissingTimestamps.Count > 0)
            Warning($"  Hiányzó időbélyegek: {string.Join(", ", m.MissingTimestamps.Select(t => $"T{(int)t}"))}");
    }

    public static void PrintTable(IReadOnlyList<MeasurementDto> items)
    {
        if (items.Count == 0)
        {
            Warning("Nincs találat.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine($"{"Azonosító",-10} {"DMC",-16} {"Gép",-8} {"Pr",2} {"Állapot",-16} {"Kezdés (T3)",-19} {"Ciklus",12} {"Átfutás",12}");
        Console.WriteLine(new string('-', 101));
        foreach (var m in items)
        {
            Console.WriteLine(
                $"{m.UniqueId,-10} {Truncate(m.DmcId, 16),-16} {Truncate(m.MachineId, 8),-8} {m.Priority?.ToString() ?? "-",2} " +
                $"{StatusText(m.Status),-16} {TimestampFormat.Format(m.StartedAt),-19} " +
                $"{DurationFormat.Format(m.Durations.MeasurementCycle),12} {DurationFormat.Format(m.Durations.TotalLeadTime),12}");
        }
        Console.WriteLine($"Összesen: {items.Count} mérés");
    }

    public static string StatusText(MeasurementStatus status) => status switch
    {
        MeasurementStatus.Created => "Létrehozva",
        MeasurementStatus.Registered => "Regisztrálva",
        MeasurementStatus.Arrived => "Mérőszobában",
        MeasurementStatus.InProgress => "Mérés alatt",
        MeasurementStatus.Finished => "Mérés kész",
        MeasurementStatus.Confirmed => "Lezárva (OK)",
        _ => status.ToString()
    };

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    private static void WriteColored(string message, ConsoleColor color)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(message);
        Console.ForegroundColor = previous;
    }
}
