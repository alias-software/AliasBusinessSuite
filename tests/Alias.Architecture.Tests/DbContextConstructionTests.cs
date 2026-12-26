using System.Reflection;
using System.Reflection.Emit;
using Microsoft.EntityFrameworkCore;

namespace Alias.Architecture.Tests;

/// <summary>
/// Security gate F-10 (T04 handover, PITFALLS "Company isolation"): code in <c>src/</c> never constructs a module DbContext
/// itself, because such a context has neither the company query filters nor the SaveChanges guard. Contexts come from
/// host-built options. The check reads the compiled IL (every <c>newobj</c> of a DbContext constructor), so target-typed
/// <c>new(...)</c>, lambdas and async methods are covered. Reflection-based construction is not: the behavioural tests
/// (<c>SyncCompanyScopeTests</c>) cover the run and the CRM port. The seeder is in <c>tools/</c>, outside this scan.
/// </summary>
public sealed class DbContextConstructionTests
{
    /// <summary>Reviewed types that build unscoped contexts. Adding an entry needs a security review.</summary>
    private static readonly string[] AllowList =
    {
        "Alias.Core.AspNetCore.Audit.CoreAuditWriter", // audit rows only, on the caller's transaction (T04 item 1)
        "Alias.Crm.Host.Database.CrmDatabase"          // migration bundle, never with a user's request
    };

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    [Fact(DisplayName = "AT-M1-16 F-10 architecture no type in src constructs a module DbContext outside the allow-list")]
    public void NoTypeConstructsAModuleContext()
    {
        var graph = DependencyGraph.Load(typeof(DbContextConstructionTests).Assembly);

        var found = graph.Projects.SelectMany(p => Constructions(Assembly.Load(new AssemblyName(p)).GetTypes())).ToList();

        Assert.Empty(found.Where(f => !AllowList.Contains(f.Owner, StringComparer.Ordinal)).Select(f => $"{f.Owner} constructs {f.Context}").Distinct());

        // The allow-list is not stale, which also proves that the scan finds constructions.
        Assert.All(AllowList, allowed => Assert.Contains(found, f => f.Owner == allowed));
    }

    [Fact(DisplayName = "AT-M1-16 F-10 architecture the scan detects new in a method, a lambda and an async method")]
    public void ScanDetectsEveryForm()
    {
        var types = typeof(Probe).GetNestedTypes(BindingFlags.NonPublic).Append(typeof(Probe));

        var found = Constructions(types).ToList();

        Assert.Equal(3, found.Count);
        Assert.All(found, f => Assert.Equal(typeof(Probe).FullName!.Replace('+', '.'), f.Owner));
    }

    /// <summary>(outermost non-generated type, context type) of every DbContext construction in <paramref name="types"/>.</summary>
    private static IEnumerable<(string Owner, string Context)> Constructions(IEnumerable<Type> types)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                foreach (var constructed in ConstructedTypes(method).Where(t => typeof(DbContext).IsAssignableFrom(t)))
                {
                    yield return (Owner(type), constructed.Name);
                }
            }
        }
    }

    /// <summary>Skips compiler-generated nesting (closures, state machines).</summary>
    private static string Owner(Type type)
    {
        var owner = type;
        while (owner.DeclaringType is { } parent && owner.Name.StartsWith('<'))
        {
            owner = parent;
        }

        return owner.FullName!.Replace('+', '.');
    }

    private static IEnumerable<Type> ConstructedTypes(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } il)
        {
            yield break;
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            short value = il[position++];
            if (value == 0xFE)
            {
                value = unchecked((short)(0xFE00 | il[position++]));
            }

            var code = OpCodesByValue[value];
            if (code == OpCodes.Newobj)
            {
                var token = BitConverter.ToInt32(il, position);
                if (method.Module.ResolveMethod(token, typeArguments, methodArguments)?.DeclaringType is { } constructed)
                {
                    yield return constructed;
                }
            }

            position += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
                _ => 4,
            };
        }
    }

    /// <summary>Never executed: only its IL is read.</summary>
    private static class Probe
    {
        public static ProbeContext Direct() => new ProbeContext();

        public static Func<DbContext> Lambda() => () => new ProbeContext();

        public static async Task<string?> Async()
        {
            await using ProbeContext context = new();
            await Task.Yield();
            return context.ToString();
        }
    }

    private sealed class ProbeContext : DbContext
    {
    }
}
