using System.Reflection;
using System.Runtime.Versioning;

namespace Alias.Core.Tests;

/// <summary>Smoke test: every Core library builds for .NET 10 and keeps its public surface in its own namespace.</summary>
public sealed class CoreAssemblyConventionsTests
{
    private static readonly Assembly[] CoreAssemblies =
    [
        typeof(Alias.Core.Domain.AssemblyMarker).Assembly,
        typeof(Alias.Core.Companies.AssemblyMarker).Assembly,
        typeof(Alias.Core.Identity.AssemblyMarker).Assembly,
        typeof(Alias.Core.Audit.AssemblyMarker).Assembly,
        typeof(Alias.Core.AspNetCore.AssemblyMarker).Assembly,
    ];

    [Fact]
    public void CoreAssembliesTargetDotNet10()
    {
        foreach (var assembly in CoreAssemblies)
        {
            var framework = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
            Assert.Equal(".NETCoreApp,Version=v10.0", framework);
        }
    }

    [Fact]
    public void CorePublicTypesLiveInTheirAssemblyNamespace()
    {
        foreach (var assembly in CoreAssemblies)
        {
            var name = assembly.GetName().Name!;
            Assert.StartsWith("Alias.Core.", name, StringComparison.Ordinal);

            var misplaced = assembly.GetExportedTypes()
                .Where(type => type.Namespace != name
                    && !(type.Namespace ?? string.Empty).StartsWith(name + ".", StringComparison.Ordinal))
                .Select(type => type.FullName);
            Assert.Empty(misplaced);
        }
    }
}
