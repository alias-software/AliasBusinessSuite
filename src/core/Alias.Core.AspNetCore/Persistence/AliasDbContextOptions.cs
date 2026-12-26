using Alias.Core.AspNetCore.Security;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>
/// Host-built context options (T04 brief items 2 and 6). Every module context of a product host is registered with
/// <see cref="AddAliasDbContext{TContext}"/>: Npgsql on the scope's shared connection (<see cref="RequestUnitOfWork"/>, one
/// <see cref="NpgsqlDataSource"/> per host), the module's migrations history table, the company scope (query filters and
/// <see cref="CompanyScopeGuard"/>) and the unit-of-work enlistment. The naming convention is applied by each context
/// itself. The seeder, the migration bundle and design-time factories build their contexts without these options: they
/// are neither filtered nor guarded (by design; they never run with a user's request).
/// </summary>
public static class AliasDbContextOptions
{
    /// <summary>
    /// Registers <typeparamref name="TContext"/> (scoped) with the host-built options, and its
    /// <see cref="ICompanyScopedDbContextFactory{TContext}"/> for components that own their transactions.
    /// </summary>
    public static IServiceCollection AddAliasDbContext<TContext>(this IServiceCollection services, string migrationsHistoryTable, string schema)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(migrationsHistoryTable);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        AddAliasPersistence(services);
        services.AddDbContext<TContext>((sp, options) =>
        {
            var unitOfWork = sp.GetRequiredService<RequestUnitOfWork>();
            options.UseNpgsql(unitOfWork.Connection, npgsql => npgsql.MigrationsHistoryTable(migrationsHistoryTable, schema));
            options.UseCompanyScope(sp.GetRequiredService<ICompanyScope>());
            ((IDbContextOptionsBuilderInfrastructure)options).AddOrUpdateExtension(new UnitOfWorkOptionsExtension(unitOfWork));
            options.AddInterceptors(UnitOfWorkEnlistment.Instance);
        });
        services.TryAddScoped<ICompanyScopedDbContextFactory<TContext>, CompanyScopedDbContextFactory<TContext>>();
        return services;
    }

    /// <summary>The host's single data source, the scoped unit of work and the scoped company scope (idempotent).</summary>
    internal static void AddAliasPersistence(IServiceCollection services)
    {
        services.TryAddSingleton(static sp => NpgsqlDataSource.Create(
            sp.GetRequiredService<Hosting.AliasDatabaseConnection>().ConnectionString));
        services.TryAddScoped<RequestUnitOfWork>();
        services.TryAddScoped<IUnitOfWork>(static sp => sp.GetRequiredService<RequestUnitOfWork>());
        services.TryAddScoped<RequestCompanyScope>();
        services.TryAddScoped<ICompanyScope>(static sp => sp.GetRequiredService<RequestCompanyScope>());
    }
}

/// <summary>Carries the scope's <see cref="RequestUnitOfWork"/> to <see cref="UnitOfWorkEnlistment"/>.</summary>
internal sealed class UnitOfWorkOptionsExtension : IDbContextOptionsExtension
{
    private readonly ExtensionInfo _info;

    public UnitOfWorkOptionsExtension(RequestUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
        _info = new ExtensionInfo(this);
    }

    public RequestUnitOfWork UnitOfWork { get; }

    public DbContextOptionsExtensionInfo Info => _info;

    public void ApplyServices(IServiceCollection services)
    {
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo : DbContextOptionsExtensionInfo
    {
        public ExtensionInfo(IDbContextOptionsExtension extension)
            : base(extension)
        {
        }

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "UnitOfWork ";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) => debugInfo["Alias:UnitOfWork"] = "1";
    }
}

/// <summary>
/// Before a host-built context saves, it joins the transaction open on the scope's unit of work (if any), so its changes
/// commit or roll back with it. Stateless (one shared instance).
/// </summary>
internal sealed class UnitOfWorkEnlistment : SaveChangesInterceptor
{
    private UnitOfWorkEnlistment()
    {
    }

    public static UnitOfWorkEnlistment Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Enlist(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Enlist(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Enlist(DbContext? context)
    {
        if (context?.GetService<IDbContextOptions>().FindExtension<UnitOfWorkOptionsExtension>() is { } extension)
        {
            extension.UnitOfWork.Enlist(context);
        }
    }
}
