using System.Reflection;
using System.Runtime.Versioning;

namespace Alias.Crm.Tests;

/// <summary>Smoke test: the CRM module is a .NET 10 class library whose public surface stays in its namespace.</summary>
public sealed class CrmAssemblyConventionsTests
{
    private static readonly Assembly CrmAssembly = typeof(Alias.Crm.AssemblyMarker).Assembly;

    [Fact]
    public void CrmModuleTargetsDotNet10()
    {
        var framework = CrmAssembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        Assert.Equal(".NETCoreApp,Version=v10.0", framework);
    }

    [Fact]
    public void CrmModuleIsALibraryNotAnExecutable()
    {
        // The deployable entry point is Alias.Crm.Host; the module itself must stay host-agnostic.
        Assert.Null(CrmAssembly.EntryPoint);
    }

    [Fact]
    public void CrmPublicTypesLiveInTheCrmNamespace()
    {
        var misplaced = CrmAssembly.GetExportedTypes()
            .Where(type => type.Namespace != "Alias.Crm"
                && !(type.Namespace ?? string.Empty).StartsWith("Alias.Crm.", StringComparison.Ordinal))
            .Select(type => type.FullName);
        Assert.Empty(misplaced);
    }
}
