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

/// <summary>Dependency rules of ADR-0002, ADR-0007 and ADR-0014.</summary>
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
        "Alias.Crm depends only on Alias.Core.* and Alias.Connect.Abstractions (never an adapter)",
        p => p == "Alias.Crm",
        p => IsCore(p) || p == "Alias.Connect.Abstractions");

    /// <summary>ADR-0014 rule 1: adapters are recognised by name only; <see cref="Classify"/> refuses any other Connect project.</summary>
    private static bool IsAdapter(string p) => p.StartsWith("Alias.Connect.Adapters.", StringComparison.Ordinal);

    /// <summary>The only class of a <c>src/</c> project (ADR-0014 rule 2, explicit lists), or null: unclassified fails the build.</summary>
    public static string? Classify(string project) => project switch
    {
        "Alias.Connect.Abstractions" or "Alias.Connect.Runtime" => "connect",
        "Alias.Crm" => "product module",
        "Alias.Crm.Host" => "product host",
        _ when IsCore(project) => "core",
        _ when IsAdapter(project) => "adapter",
        _ => null,
    };

    public static readonly DependencyRule OnlyHostsReferenceAdapters = new(
        "only product hosts reference an adapter (ADR-0014 rule 3, amends ADR-0007)",
        p => Classify(p) != "product host",
        p => !IsAdapter(p));

    public static readonly DependencyRule AdaptersReferenceOnlyAbstractionsAndDomain = new(
        "an adapter depends only on Alias.Connect.Abstractions and Alias.Core.Domain (ADR-0014 rule 3)",
        IsAdapter,
        p => p is "Alias.Connect.Abstractions" or "Alias.Core.Domain");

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
        [nameof(OnlyHostsReferenceAdapters)] = OnlyHostsReferenceAdapters,
        [nameof(AdaptersReferenceOnlyAbstractionsAndDomain)] = AdaptersReferenceOnlyAbstractionsAndDomain,
        [nameof(NothingDependsOnHostsOrTests)] = NothingDependsOnHostsOrTests,
    };
}
