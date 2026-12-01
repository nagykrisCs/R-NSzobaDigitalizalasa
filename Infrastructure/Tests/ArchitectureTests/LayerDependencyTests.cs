using System.Reflection;
using System.Reflection.Emit;

namespace ZeissMeasurementTracking.Infrastructure.Tests.ArchitectureTests;

/// <summary>
/// Az onion architektúra szabályainak ellenőrzése.
///
/// Amíg külön projektek voltak, a fordító nem engedte, hogy pl. a Domain hivatkozzon az Infrastructure-re.
/// Egyetlen projektben ezt már semmi sem akadályozza – ezért ez a teszt pótolja: végigmegy minden
/// típuson, és megnézi, milyen más típusokra hivatkozik (mezők, tulajdonságok, paraméterek, ősosztályok,
/// ÉS a lefordított metódustörzsek IL-kódja is, így pl. egy "new ConsoleFileLogger()" is lebukik).
///
/// Szabályok (a függőség mindig BEFELÉ mutat):
///   Common         → csak .NET (System.*)
///   Domain         → Common, .NET
///   Application    → Domain, Common, .NET (+ a DI-regisztrációhoz Microsoft.Extensions.DependencyInjection)
///   Infrastructure → bármi
/// </summary>
public sealed class LayerDependencyTests
{
    private const string Root = "ZeissMeasurementTracking";

    [Fact]
    public void Common_DependsOnNothing() =>
        AssertLayer($"{Root}.Common", allowedOwnLayers: [$"{Root}.Common"], allowedExternal: ["System"]);

    [Fact]
    public void Domain_DependsOnlyOnCommon() =>
        AssertLayer($"{Root}.Domain", allowedOwnLayers: [$"{Root}.Domain", $"{Root}.Common"], allowedExternal: ["System"]);

    [Fact]
    public void Application_DoesNotDependOnInfrastructure() =>
        AssertLayer($"{Root}.Application",
            allowedOwnLayers: [$"{Root}.Application", $"{Root}.Domain", $"{Root}.Common"],
            allowedExternal: ["System", "Microsoft.Extensions.DependencyInjection"]);

    private static void AssertLayer(string layer, string[] allowedOwnLayers, string[] allowedExternal)
    {
        var violations = typeof(LayerDependencyTests).Assembly.GetTypes()
            .Where(t => InNamespace(t.Namespace, layer))
            .SelectMany(t => ReferencedTypes(t).Select(r => (Source: t, Target: r)))
            .Where(x => !IsAllowed(x.Target, allowedOwnLayers, allowedExternal))
            .Select(x => $"{Display(x.Source)} → {x.Target.FullName}")
            .Distinct()
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToList();

        Assert.True(violations.Count == 0,
            $"A(z) {layer} réteg tiltott függőségei ({violations.Count}):\n  " + string.Join("\n  ", violations.Take(20)));
    }

    private static bool IsAllowed(Type type, string[] ownLayers, string[] external)
    {
        var ns = type.Namespace;
        if (ns is null || type.Name.StartsWith('<')) return true;             // fordító által generált segédtípusok
        if (ns.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)) return true;
        if (InNamespace(ns, Root)) return ownLayers.Any(l => InNamespace(ns, l));
        return external.Any(e => InNamespace(ns, e));
    }

    private static bool InNamespace(string? ns, string prefix) =>
        ns is not null && (ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal));

    private static string Display(Type t) => t.DeclaringType is { } outer && t.Name.StartsWith('<') ? Display(outer) : t.FullName ?? t.Name;

    // ------------------------------------------------------------------ hivatkozott típusok gyűjtése

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        var found = new HashSet<Type>();
        void Add(Type? t)
        {
            if (t is null) return;
            if (t.HasElementType) { Add(t.GetElementType()); return; }
            if (t.IsGenericParameter) return;
            if (t.IsGenericType && !t.IsGenericTypeDefinition)
            {
                foreach (var arg in t.GetGenericArguments()) Add(arg);
                t = t.GetGenericTypeDefinition();
            }
            found.Add(t);
        }

        Add(type.BaseType);
        foreach (var i in type.GetInterfaces()) Add(i);
        foreach (var f in type.GetFields(All)) Add(f.FieldType);
        foreach (var p in type.GetProperties(All)) Add(p.PropertyType);

        foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
        {
            if (method is MethodInfo mi) Add(mi.ReturnType);
            foreach (var p in method.GetParameters()) Add(p.ParameterType);
            foreach (var t in TypesUsedInBody(method)) Add(t);
        }

        return found;
    }

    /// <summary>A metódustörzs IL-kódjában hivatkozott típusok (new, hívás, mezőelérés, típuskonverzió…).</summary>
    private static IEnumerable<Type> TypesUsedInBody(MethodBase method)
    {
        byte[]? il;
        try { il = method.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException) { yield break; }
        if (il is null) yield break;

        var module = method.Module;
        var typeArgs = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
        var methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;

        var position = 0;
        while (position < il.Length)
        {
            OpCode opCode;
            if (il[position] == 0xFE && position + 1 < il.Length)
            {
                opCode = TwoByteOpCodes[il[position + 1]];
                position += 2;
            }
            else
            {
                opCode = OneByteOpCodes[il[position]];
                position += 1;
            }

            switch (opCode.OperandType)
            {
                case OperandType.InlineType:
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineTok:
                    var token = BitConverter.ToInt32(il, position);
                    Type? resolved = null;
                    try
                    {
                        resolved = module.ResolveMember(token, typeArgs, methodArgs) switch
                        {
                            Type t => t,
                            MemberInfo m => m.DeclaringType,
                            _ => null
                        };
                    }
                    catch (Exception ex) when (ex is ArgumentException or BadImageFormatException or TypeLoadException) { }
                    if (resolved is not null) yield return resolved;
                    position += 4;
                    break;
                case OperandType.InlineSwitch:
                    position += 4 + BitConverter.ToInt32(il, position) * 4;
                    break;
                default:
                    position += OperandSize(opCode.OperandType);
                    break;
            }
        }
    }

    private static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        _ => 4
    };

    private static readonly OpCode[] OneByteOpCodes = new OpCode[256];
    private static readonly OpCode[] TwoByteOpCodes = new OpCode[256];

    static LayerDependencyTests()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is not OpCode code) continue;
            var value = (ushort)code.Value;
            if (value < 0x100) OneByteOpCodes[value] = code;
            else if ((value & 0xFF00) == 0xFE00) TwoByteOpCodes[value & 0xFF] = code;
        }
    }
}
