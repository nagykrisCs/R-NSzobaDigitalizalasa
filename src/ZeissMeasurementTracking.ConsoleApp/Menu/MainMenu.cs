using Microsoft.Extensions.DependencyInjection;
using ZeissMeasurementTracking.Application.Common;
using ZeissMeasurementTracking.ConsoleApp.UI;
using ZeissMeasurementTracking.Domain.Exceptions;

namespace ZeissMeasurementTracking.ConsoleApp.Menu;

/// <summary>
/// A főmenü ciklusa. Minden menüpont-végrehajtás saját DI-"scope"-ot kap, így minden
/// művelet friss DbContext-tel dolgozik (ez a webes alkalmazásokban a kérésenkénti scope megfelelője).
///
/// A hibakezelés itt, központilag történik: az üzleti hibák (DomainException és leszármazottai)
/// érthető üzenetként jelennek meg, a program nem áll le.
/// </summary>
public sealed class MainMenu
{
    private const string ExitKey = "0";
    private readonly IServiceScopeFactory _scopeFactory;

    public MainMenu(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task RunAsync(CancellationToken ct = default)
    {
        while (!ct.IsCancellationRequested)
        {
            using var scope = _scopeFactory.CreateScope();
            var commands = scope.ServiceProvider.GetServices<MenuCommand>()
                .OrderBy(c => c.Key.Length).ThenBy(c => c.Key, StringComparer.Ordinal)   // "10" a "9" után
                .ToList();

            PrintMenu(commands);
            Console.Write("Válassz: ");
            var choice = Console.ReadLine()?.Trim();

            if (choice is null || choice == ExitKey) return;   // null: a bemenet véget ért

            var command = commands.FirstOrDefault(c => c.Key == choice);
            if (command is null)
            {
                ConsoleOutput.Warning("Nincs ilyen menüpont.");
                continue;
            }

            await ExecuteSafelyAsync(command, ct);
        }
    }

    private static async Task ExecuteSafelyAsync(MenuCommand command, CancellationToken ct)
    {
        try
        {
            // POLIMORFIZMUS: nem tudjuk és nem is érdekel, melyik konkrét parancs fut.
            await command.ExecuteAsync(ct);
        }
        catch (DomainException ex)            // üzleti szabály sérült (pl. rossz időrend)
        {
            ConsoleOutput.Error($"Érvénytelen adat: {ex.Message}");
        }
        catch (NotFoundException ex)
        {
            ConsoleOutput.Warning(ex.Message);
        }
        catch (Exception ex) when (ex is FileNotFoundException or NotSupportedException or IOException)
        {
            ConsoleOutput.Error(ex.Message);
        }
        catch (OperationCanceledException)
        {
            ConsoleOutput.Warning("Művelet megszakítva.");
        }
    }

    private static void PrintMenu(IEnumerable<MenuCommand> commands)
    {
        ConsoleOutput.Heading("ZEISS CALYPSO – Mérőszobai nyomonkövetés (prototípus)");
        foreach (var command in commands)
            Console.WriteLine($"  {command.Key}. {command.Title}");
        Console.WriteLine($"  {ExitKey}. Kilépés");
    }
}
