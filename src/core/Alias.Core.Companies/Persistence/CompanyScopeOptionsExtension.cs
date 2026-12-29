using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.Companies.Persistence;

/// <summary>
/// Company scoping of a context built from host options (ADR-0004 §3, T04 brief item 6): carries the request's
/// <see cref="ICompanyScope"/>, which the company query filters of the module contexts and the
/// <see cref="CompanyScopeGuard"/> read. Added by <see cref="CompanyScopeDbContextOptionsExtensions.UseCompanyScope"/>.
/// A context built without it (seeder, migration bundle, design time) is neither filtered nor guarded.
/// </summary>
public sealed class CompanyScopeOptionsExtension : IDbContextOptionsExtension
{
    private readonly ExtensionInfo _info;

    public CompanyScopeOptionsExtension(ICompanyScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Scope = scope;
        _info = new ExtensionInfo(this);
    }

    public ICompanyScope Scope { get; }

    public DbContextOptionsExtensionInfo Info => _info;

    /// <summary>The scope carried by <paramref name="options"/>, or null when the context is not company-scoped.</summary>
    public static ICompanyScope? ScopeOf(IDbContextOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.FindExtension<CompanyScopeOptionsExtension>()?.Scope;
    }

    public void ApplyServices(IServiceCollection services)
    {
    }

    public void Validate(IDbContextOptions options)
    {
    }

    /// <summary>No internal services: every scope shares EF's internal service provider.</summary>
    private sealed class ExtensionInfo : DbContextOptionsExtensionInfo
    {
        public ExtensionInfo(IDbContextOptionsExtension extension)
            : base(extension)
        {
        }

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "CompanyScope ";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
            ArgumentNullException.ThrowIfNull(debugInfo);
            debugInfo["Alias:CompanyScope"] = "1";
        }
    }
}

/// <summary>Installs company scoping (query-filter scope, SaveChanges guard) and the version increment on host-built context options.</summary>
public static class CompanyScopeDbContextOptionsExtensions
{
    public static DbContextOptionsBuilder UseCompanyScope(this DbContextOptionsBuilder builder, ICompanyScope scope)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(scope);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new CompanyScopeOptionsExtension(scope));

        // The guard first: it must see a changed company before anything detects the changes.
        builder.AddInterceptors(CompanyScopeGuard.Instance, VersionIncrement.Instance);
        return builder;
    }
}
