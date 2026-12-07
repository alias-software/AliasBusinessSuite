namespace Alias.Architecture.Tests;

/// <summary>A module boundary: projects matching <see cref="AppliesTo"/> may depend only on ALIAS projects matching <see cref="MayDependOn"/>.</summary>
internal sealed record DependencyRule(string Name, Func<string, bool> AppliesTo, Func<string, bool> MayDependOn)
{
    public IReadOnlyList<string> Violations(DependencyGraph graph) =>
        [.. graph.Projects
            .Where(AppliesTo)
            .Order(StringComparer.Ordinal)
            .SelectMany(project => graph.DependenciesOf(project)
                .Where(dependency => !MayDependOn(dependency))
                .Order(StringComparer.Ordinal)
                .Select(dependency => $"{project} -> {dependency}"))];
}

/// <summary>Dependency rules of ADR-0002 and ADR-0007.</summary>
internal static class DependencyRules
{
    private static bool IsCore(string p) => p.StartsWith("Alias.Core.", StringComparison.Ordinal);

    private static bool IsConnect(string p) => p.StartsWith("Alias.Connect.", StringComparison.Ordinal);

    private static bool IsTestOrHost(string p) =>
        p.EndsWith(".Host", StringComparison.Ordinal) || p.EndsWith("Tests", StringComparison.Ordinal);

    public static readonly DependencyRule CoreReferencesNoProductOrConnect = new(
        "Alias.Core.* depends only on Alias.Core.*",
        IsCore,
        IsCore);

    public static readonly DependencyRule ConnectAbstractionsReferenceNoProduct = new(
        "Alias.Connect.Abstractions depends only on Alias.Core.*",
        p => p == "Alias.Connect.Abstractions",
        IsCore);

    public static readonly DependencyRule ConnectReferencesNoProduct = new(
        "Alias.Connect.* depends only on Alias.Core.* and Alias.Connect.*",
        IsConnect,
        p => IsCore(p) || IsConnect(p));

    public static readonly DependencyRule CrmUsesOnlyCoreAndConnectAbstractions = new(
        "Alias.Crm depends only on Alias.Core.* and Alias.Connect.Abstractions (never Alias.Connect.Mock or another adapter)",
        p => p == "Alias.Crm",
        p => IsCore(p) || p == "Alias.Connect.Abstractions");

    private static bool IsAdapter(string p) => IsConnect(p) && p is not ("Alias.Connect.Abstractions" or "Alias.Connect.Runtime");

    public static readonly DependencyRule ConnectRuntimeReferencesNoAdapter = new(
        "Alias.Connect.Abstractions and Alias.Connect.Runtime never depend on an adapter (adapters plug in through IErpAdapter)",
        p => p is "Alias.Connect.Abstractions" or "Alias.Connect.Runtime",
        p => !IsAdapter(p));

    public static readonly DependencyRule ProductsReferenceNoAdapter = new(
        "products (Alias.Crm, Alias.Crm.Host) reference only the Connect abstractions and runtime, never an adapter such as Alias.Connect.Mock (ADR-0007)",
        p => p.StartsWith("Alias.Crm", StringComparison.Ordinal),
        p => !IsAdapter(p));

    public static readonly DependencyRule NothingDependsOnHostsOrTests = new(
        "no ALIAS project depends on a host or a test project",
        _ => true,
        p => !IsTestOrHost(p));

    public static IReadOnlyDictionary<string, DependencyRule> All { get; } = new Dictionary<string, DependencyRule>(StringComparer.Ordinal)
    {
        [nameof(CoreReferencesNoProductOrConnect)] = CoreReferencesNoProductOrConnect,
        [nameof(ConnectAbstractionsReferenceNoProduct)] = ConnectAbstractionsReferenceNoProduct,
        [nameof(ConnectReferencesNoProduct)] = ConnectReferencesNoProduct,
        [nameof(CrmUsesOnlyCoreAndConnectAbstractions)] = CrmUsesOnlyCoreAndConnectAbstractions,
        [nameof(ConnectRuntimeReferencesNoAdapter)] = ConnectRuntimeReferencesNoAdapter,
        [nameof(ProductsReferenceNoAdapter)] = ProductsReferenceNoAdapter,
        [nameof(NothingDependsOnHostsOrTests)] = NothingDependsOnHostsOrTests,
    };
}
