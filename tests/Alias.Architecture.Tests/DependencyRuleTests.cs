using System.Xml.Linq;

namespace Alias.Architecture.Tests;

/// <summary>Enforces the module boundaries of ADR-0002 on the real build output.</summary>
public sealed class DependencyRuleTests
{
    private static readonly string[] ExpectedProjects =
    [
        "Alias.Core.Domain",
        "Alias.Core.Companies",
        "Alias.Core.Identity",
        "Alias.Core.Audit",
        "Alias.Core.AspNetCore",
        "Alias.Connect.Abstractions",
        "Alias.Connect.Runtime",
        "Alias.Connect.Adapters.Mock",
        "Alias.Crm",
        "Alias.Crm.Host",
    ];

    private static readonly Lazy<DependencyGraph> Graph = new(() => DependencyGraph.Load(typeof(DependencyRuleTests).Assembly));

    [Fact]
    public void GraphCoversEverySourceProject()
    {
        // Guards against a vacuous pass: the rules below are only meaningful if every project is in the graph.
        Assert.Equal(ExpectedProjects.Order(StringComparer.Ordinal), Graph.Value.Projects.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SolutionSourceProjectsMatchExpectedProjects()
    {
        // A new src/ project that this test assembly does not reference would escape the graph checks;
        // the solution file is the authoritative project list.
        var solution = FindSolutionFile();
        var sourceProjects = XDocument.Load(solution).Descendants("Project")
            .Select(project => (string?)project.Attribute("Path") ?? string.Empty)
            .Where(path => path.Replace('\\', '/').StartsWith("src/", StringComparison.Ordinal))
            .Select(Path.GetFileNameWithoutExtension)
            .Order(StringComparer.Ordinal);

        Assert.Equal(ExpectedProjects.Order(StringComparer.Ordinal), sourceProjects);
    }

    private static string FindSolutionFile()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "AliasBusinessSuite.slnx");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("AliasBusinessSuite.slnx not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [InlineData(nameof(DependencyRules.CoreReferencesNoProductOrConnect))]
    [InlineData(nameof(DependencyRules.ConnectAbstractionsReferenceNoProduct))]
    [InlineData(nameof(DependencyRules.ConnectReferencesNoProduct))]
    [InlineData(nameof(DependencyRules.CrmUsesOnlyCoreAndConnectAbstractions))]
    [InlineData(nameof(DependencyRules.OnlyHostsReferenceAdapters))]
    [InlineData(nameof(DependencyRules.AdaptersReferenceOnlyAbstractionsAndDomain))]
    [InlineData(nameof(DependencyRules.NothingDependsOnHostsOrTests))]
    public void SourceProjectsRespectDependencyRule(string ruleName)
    {
        var rule = DependencyRules.All[ruleName];

        Assert.Empty(rule.Violations(Graph.Value));
    }

    [Fact]
    public void EveryRuleIsExercised()
    {
        var exercised = typeof(DependencyRuleTests).GetMethod(nameof(SourceProjectsRespectDependencyRule))!
            .GetCustomAttributes(typeof(InlineDataAttribute), inherit: false)
            .Cast<InlineDataAttribute>()
            .Select(data => (string)data.Data[0]!);

        Assert.Equal(DependencyRules.All.Keys.Order(StringComparer.Ordinal), exercised.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CrmRuleDetectsTransitiveReferenceToAnAdapter()
    {
        // Synthetic graph: CRM reaches the mock adapter through an intermediate project.
        var graph = new DependencyGraph(new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            ["Alias.Crm"] = ["Alias.Core.Domain", "Alias.Connect.Abstractions"],
            ["Alias.Connect.Abstractions"] = ["Alias.Connect.Adapters.Mock"],
        });

        var violations = DependencyRules.CrmUsesOnlyCoreAndConnectAbstractions.Violations(graph);

        Assert.Equal(["Alias.Crm -> Alias.Connect.Adapters.Mock"], violations);
    }

    [Fact(DisplayName = "ADR-0014 every source project has exactly one explicit class, and an unclassified project is reported")]
    public void EverySourceProjectIsClassified()
    {
        Assert.DoesNotContain(Graph.Value.Projects, p => DependencyRules.Classify(p) is null);

        Assert.Null(DependencyRules.Classify("Alias.Connect.Scheduler"));
        Assert.Null(DependencyRules.Classify("Alias.Connect.Mock"));
        Assert.Null(DependencyRules.Classify("Alias.Crm.Reports"));
    }

    [Fact(DisplayName = "ADR-0014 the adapter rules allow a host to reference an adapter and detect a runtime, a module or an adapter that breaks them")]
    public void AdapterRulesDetectForbiddenReferences()
    {
        var graph = new DependencyGraph(new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            ["Alias.Crm.Host"] = ["Alias.Crm", "Alias.Connect.Runtime", "Alias.Connect.Adapters.Mock"],
            ["Alias.Crm"] = ["Alias.Connect.Adapters.Mock"],
            ["Alias.Connect.Runtime"] = ["Alias.Connect.Abstractions", "Alias.Connect.Adapters.Mock"],
            ["Alias.Connect.Adapters.Mock"] = ["Alias.Connect.Abstractions", "Alias.Core.Domain", "Alias.Core.Audit"],
        });

        Assert.Equal(
            ["Alias.Connect.Runtime -> Alias.Connect.Adapters.Mock", "Alias.Crm -> Alias.Connect.Adapters.Mock"],
            DependencyRules.OnlyHostsReferenceAdapters.Violations(graph));
        Assert.Equal(
            ["Alias.Connect.Adapters.Mock -> Alias.Core.Audit"],
            DependencyRules.AdaptersReferenceOnlyAbstractionsAndDomain.Violations(graph));
    }

    [Fact]
    public void CoreRuleDetectsReferenceToProduct()
    {
        var graph = new DependencyGraph(new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            ["Alias.Core.Companies"] = ["Alias.Core.Domain", "Alias.Crm"],
        });

        var violations = DependencyRules.CoreReferencesNoProductOrConnect.Violations(graph);

        Assert.Equal(["Alias.Core.Companies -> Alias.Crm"], violations);
    }
}
