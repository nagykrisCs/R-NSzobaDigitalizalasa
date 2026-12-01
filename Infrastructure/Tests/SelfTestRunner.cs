using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace ZeissMeasurementTracking.Infrastructure.Tests;

/// <summary>
/// A beépített tesztek futtatója (dotnet run -- --selftest). Megkeres minden [Fact] / [Theory] metódust
/// az Infrastructure.Tests névtérben, és mindegyiket új tesztosztály-példányon futtatja
/// (mint az xUnit: a konstruktor az előkészítés, a Dispose a takarítás).
/// Kilépési kód: 0 = minden sikeres, 1 = volt hiba (CI-ben / szkriptben is használható).
/// </summary>
public static class SelfTestRunner
{
    public static async Task<int> RunAsync()
    {
        var testClasses = typeof(SelfTestRunner).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
                        && t.Namespace?.StartsWith(typeof(SelfTestRunner).Namespace!, StringComparison.Ordinal) == true
                        && t.GetMethods().Any(m => m.GetCustomAttribute<FactAttribute>() is not null))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();

        var stopwatch = Stopwatch.StartNew();
        int passed = 0, failed = 0;
        var failures = new List<string>();

        foreach (var testClass in testClasses)
        {
            var classFailed = 0;
            var classCount = 0;
            foreach (var (method, arguments) in Cases(testClass))
            {
                classCount++;
                var name = $"{testClass.Name}.{method.Name}{(arguments.Length > 0 ? $"({string.Join(", ", arguments.Select(a => a ?? "null"))})" : "")}";
                var error = await RunCaseAsync(testClass, method, arguments);
                if (error is null)
                {
                    passed++;
                }
                else
                {
                    failed++;
                    classFailed++;
                    failures.Add($"✗ {name}\n    {error.Replace("\n", "\n    ")}");
                }
            }

            WriteColored(classFailed == 0 ? ConsoleColor.Green : ConsoleColor.Red,
                $"{(classFailed == 0 ? "✓" : "✗")} {testClass.Name,-42} {classCount - classFailed}/{classCount}");
        }

        Console.WriteLine();
        foreach (var failure in failures) WriteColored(ConsoleColor.Red, failure);

        WriteColored(failed == 0 ? ConsoleColor.Green : ConsoleColor.Red,
            $"{(failed == 0 ? "SIKERES" : "HIBÁS")}: {passed} sikeres, {failed} hibás, összesen {passed + failed} teszt ({stopwatch.Elapsed.TotalSeconds:0.0} mp)");
        return failed == 0 ? 0 : 1;
    }

    private static IEnumerable<(MethodInfo Method, object?[] Arguments)> Cases(Type testClass)
    {
        foreach (var method in testClass.GetMethods().Where(m => m.GetCustomAttribute<FactAttribute>() is not null).OrderBy(m => m.MetadataToken))
        {
            if (method.GetCustomAttribute<TheoryAttribute>() is null)
            {
                yield return (method, []);
                continue;
            }

            var parameters = method.GetParameters();
            foreach (var data in method.GetCustomAttributes<InlineDataAttribute>())
                yield return (method, data.Data.Select((value, i) => ConvertArgument(value, parameters[i].ParameterType)).ToArray());
        }
    }

    private static object? ConvertArgument(object? value, Type target)
    {
        if (value is null) return null;
        var type = Nullable.GetUnderlyingType(target) ?? target;
        return type.IsInstanceOfType(value) ? value : Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }

    /// <returns>null, ha sikeres; különben a hiba leírása.</returns>
    private static async Task<string?> RunCaseAsync(Type testClass, MethodInfo method, object?[] arguments)
    {
        object? instance = null;
        try
        {
            instance = Activator.CreateInstance(testClass);
            var result = method.Invoke(instance, arguments);
            if (result is Task task) await task;
            return null;
        }
        catch (Exception ex)
        {
            var actual = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            return actual is AssertionException
                ? actual.Message
                : $"{actual.GetType().Name}: {actual.Message}\n{actual.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}";
        }
        finally
        {
            try
            {
                if (instance is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync();
                else if (instance is IDisposable disposable) disposable.Dispose();
            }
            catch (Exception ex)
            {
                WriteColored(ConsoleColor.Yellow, $"  (takarítási hiba: {testClass.Name}.{method.Name}: {ex.Message})");
            }
        }
    }

    private static void WriteColored(ConsoleColor color, string text)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }
}
