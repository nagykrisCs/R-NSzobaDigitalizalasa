using System.Collections;

namespace ZeissMeasurementTracking.Infrastructure.Tests;

// =============================================================================================
// Minimális, NuGet-mentes tesztkeretrendszer.
//
// Miért nem xUnit? Az xUnit NuGet-csomag, a vállalati proxy pedig blokkolja a nuget.org-ot; ráadásul
// egyetlen projekt van, így egy csomag hiánya az egész alkalmazás fordítását megakasztaná.
// Az attribútumok és az Assert metódusai az xUnit neveit követik, így a tesztek később minimális
// módosítással átvihetők egy valódi xUnit-projektbe, ha a NuGet-hozzáférés rendeződik.
//
// Futtatás:  dotnet run -- --selftest
// =============================================================================================

/// <summary>Paraméter nélküli teszt.</summary>
[AttributeUsage(AttributeTargets.Method)]
public class FactAttribute : Attribute;

/// <summary>Paraméteres teszt; az esetek [InlineData]-ból jönnek.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TheoryAttribute : FactAttribute;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class InlineDataAttribute(params object?[] data) : Attribute
{
    public object?[] Data { get; } = data;
}

/// <summary>Sikertelen ellenőrzés.</summary>
public sealed class AssertionException(string message) : Exception(message);

/// <summary>Ellenőrzések (az xUnit Assert nevei szerint).</summary>
public static class Assert
{
    public static void Equal<T>(T expected, T actual)
    {
        if (expected is not string && actual is not string && expected is IEnumerable e && actual is IEnumerable a)
        {
            var left = e.Cast<object?>().ToList();
            var right = a.Cast<object?>().ToList();
            if (!left.SequenceEqual(right))
                Fail($"A sorozatok nem egyeznek.\n  Várt:    [{Format(left)}]\n  Kapott:  [{Format(right)}]");
            return;
        }

        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            Fail($"Nem egyenlő.\n  Várt:    {expected?.ToString() ?? "null"}\n  Kapott:  {actual?.ToString() ?? "null"}");
    }

    public static void Equal<T>(IEnumerable<T> expected, IEnumerable<T> actual) => Equal<IEnumerable>(expected, actual);

    public static void Equal(double expected, double actual, int precision)
    {
        if (Math.Round(expected, precision) != Math.Round(actual, precision))
            Fail($"Nem egyenlő ({precision} tizedesjegyre).\n  Várt:    {expected}\n  Kapott:  {actual}");
    }

    public static void True(bool condition, string? message = null)
    {
        if (!condition) Fail(message ?? "Igaznak kellett volna lennie.");
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition) Fail(message ?? "Hamisnak kellett volna lennie.");
    }

    public static void Null(object? value)
    {
        if (value is not null) Fail($"Null értéket vártunk, kapott: {value}");
    }

    public static void NotNull(object? value)
    {
        if (value is null) Fail("Nem null értéket vártunk.");
    }

    public static void Empty(IEnumerable collection)
    {
        var items = collection.Cast<object?>().ToList();
        if (items.Count != 0) Fail($"Üres gyűjteményt vártunk, {items.Count} elem van benne: [{Format(items)}]");
    }

    public static T Single<T>(IEnumerable<T> collection)
    {
        var items = collection.ToList();
        if (items.Count != 1) Fail($"Pontosan 1 elemet vártunk, {items.Count} van.");
        return items[0];
    }

    public static void Contains(string expectedSubstring, string? actual)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
            Fail($"A szöveg nem tartalmazza: '{expectedSubstring}'.\n  Szöveg: {actual}");
    }

    public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter)
    {
        if (!collection.Any(item => filter(item))) Fail("Egyetlen elem sem felel meg a feltételnek.");
    }

    public static void All<T>(IEnumerable<T> collection, Action<T> check)
    {
        foreach (var item in collection) check(item);
    }

    public static TException Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex as TException is { } match && ex.GetType() == typeof(TException)
                ? match
                : throw new AssertionException($"{typeof(TException).Name} kivételt vártunk, de {ex.GetType().Name} jött: {ex.Message}");
        }
        throw new AssertionException($"{typeof(TException).Name} kivételt vártunk, de nem dobott kivételt.");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            return ex as TException is { } match && ex.GetType() == typeof(TException)
                ? match
                : throw new AssertionException($"{typeof(TException).Name} kivételt vártunk, de {ex.GetType().Name} jött: {ex.Message}");
        }
        throw new AssertionException($"{typeof(TException).Name} kivételt vártunk, de nem dobott kivételt.");
    }

    private static string Format(IEnumerable<object?> items) => string.Join(", ", items.Select(i => i?.ToString() ?? "null"));

    private static void Fail(string message) => throw new AssertionException(message);
}
