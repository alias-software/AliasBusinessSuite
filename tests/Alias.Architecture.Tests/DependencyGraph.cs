using System.Reflection;
using System.Text.Json;

namespace Alias.Architecture.Tests;

/// <summary>
/// Project-to-project dependency graph of the ALIAS assemblies.
/// Edges come from two sources so that a forbidden reference is caught whether or not the compiler kept it:
/// the declared project references recorded in this test assembly's <c>deps.json</c>, and the assembly
/// references actually present in each compiled assembly's metadata.
/// </summary>
internal sealed class DependencyGraph
{
    private const string Prefix = "Alias.";
    private readonly Dictionary<string, HashSet<string>> _edges;

    public DependencyGraph(IReadOnlyDictionary<string, IReadOnlyCollection<string>> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        _edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (project, dependencies) in edges)
        {
            Node(project).UnionWith(dependencies);
            foreach (var dependency in dependencies)
            {
                Node(dependency);
            }
        }
    }

    public IReadOnlyCollection<string> Projects => _edges.Keys;

    /// <summary>All ALIAS projects reachable from <paramref name="project"/> (excluding itself).</summary>
    public IReadOnlySet<string> DependenciesOf(string project)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(_edges.TryGetValue(project, out var direct) ? direct : []);
        while (pending.TryPop(out var next))
        {
            if (seen.Add(next) && _edges.TryGetValue(next, out var further))
            {
                foreach (var dependency in further)
                {
                    pending.Push(dependency);
                }
            }
        }

        seen.Remove(project);
        return seen;
    }

    /// <summary>Builds the graph for every ALIAS project referenced by <paramref name="rootAssembly"/>.</summary>
    public static DependencyGraph Load(Assembly rootAssembly)
    {
        ArgumentNullException.ThrowIfNull(rootAssembly);
        var depsPath = Path.Combine(AppContext.BaseDirectory, rootAssembly.GetName().Name + ".deps.json");
        using var document = JsonDocument.Parse(File.ReadAllText(depsPath));
        var root = document.RootElement;

        var projects = root.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "project")
            .Select(library => NameOf(library.Name))
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name != rootAssembly.GetName().Name)
            .ToHashSet(StringComparer.Ordinal);

        var edges = projects.ToDictionary(p => p, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);

        // Declared project references (kept by the SDK even when no type from the reference is used).
        foreach (var target in root.GetProperty("targets").EnumerateObject())
        {
            foreach (var library in target.Value.EnumerateObject())
            {
                var name = NameOf(library.Name);
                if (edges.TryGetValue(name, out var declared) && library.Value.TryGetProperty("dependencies", out var dependencies))
                {
                    declared.UnionWith(dependencies.EnumerateObject().Select(d => d.Name).Where(projects.Contains));
                }
            }
        }

        // References present in compiled metadata.
        foreach (var project in projects)
        {
            var referenced = Assembly.Load(new AssemblyName(project)).GetReferencedAssemblies()
                .Select(reference => reference.Name ?? string.Empty)
                .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal));
            edges[project].UnionWith(referenced);
        }

        return new DependencyGraph(edges.ToDictionary(e => e.Key, e => (IReadOnlyCollection<string>)e.Value, StringComparer.Ordinal));
    }

    private HashSet<string> Node(string project)
    {
        if (!_edges.TryGetValue(project, out var set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            _edges[project] = set;
        }

        return set;
    }

    private static string NameOf(string libraryKey) => libraryKey.Split('/')[0];
}
