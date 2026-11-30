using ZeissMeasurementTracking.Application.Common;

namespace ZeissMeasurementTracking.ConsoleApp.UI;

/// <summary>
/// Konzolos beolvasás segédfüggvényei. Addig kérdeznek újra, amíg érvényes választ nem kapnak,
/// így a menüparancsoknak nem kell a bemenet formai ellenőrzésével foglalkozniuk.
/// (Ez csak FORMAI ellenőrzés; az üzleti szabályokat a Domain réteg ellenőrzi.)
/// </summary>
public static class ConsoleInput
{
    public static string ReadRequired(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt}: ");
            var text = Console.ReadLine()?.Trim();
            if (!string.IsNullOrEmpty(text)) return text;
            if (text is null) throw new OperationCanceledException(); // bemenet vége (Ctrl+Z / Ctrl+D)
            ConsoleOutput.Warning("A mező kitöltése kötelező.");
        }
    }

    public static int ReadInt(string prompt, int min, int max)
    {
        while (true)
        {
            var text = ReadRequired($"{prompt} ({min}–{max})");
            if (int.TryParse(text, out var value) && value >= min && value <= max) return value;
            ConsoleOutput.Warning($"{min} és {max} közötti egész számot adj meg.");
        }
    }

    /// <summary>Opcionális időpont: üres Enter = nincs megadva (null). "most" = aktuális idő.</summary>
    public static DateTime? ReadOptionalTimestamp(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt} [üres = nincs, 'most', vagy éééé.hh.nn óó:pp:mm]: ");
            var text = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(text)) return null;
            if (text.Equals("most", StringComparison.OrdinalIgnoreCase))
                return DateTime.Now.AddTicks(-(DateTime.Now.Ticks % TimeSpan.TicksPerSecond));
            if (TimestampFormat.TryParse(text, out var value)) return value;
            ConsoleOutput.Warning($"Érvénytelen formátum. Elfogadott: {TimestampFormat.AcceptedFormatsDescription}");
        }
    }

    public static DateTime ReadRequiredTimestamp(string prompt)
    {
        while (true)
        {
            if (ReadOptionalTimestamp(prompt) is { } value) return value;
            ConsoleOutput.Warning("Az időpont megadása kötelező.");
        }
    }
}
