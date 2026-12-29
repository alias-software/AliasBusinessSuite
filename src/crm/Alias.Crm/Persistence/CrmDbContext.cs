using System.Reflection;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Identity.Persistence;
using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.Persistence;

/// <summary>
/// CRM module persistence (schema <c>crm</c>, history table <c>crm.__ef_migrations_crm</c>, ADR-0002).
/// References Core tables (<c>core.companies</c>, <c>core.users</c>) without owning them.
/// </summary>
public sealed class CrmDbContext : DbContext
{
    public const string Schema = "crm";

    public const string MigrationsHistoryTable = "__ef_migrations_crm";

    /// <summary>Unique index on (company, code key): names the constraint of a duplicate-code violation (D-40).</summary>
    public const string AccountCodeIndex = "ux_accounts_company_id_code";

    private static readonly MethodInfo CompanyFilterMethod =
        typeof(CrmDbContext).GetMethod(nameof(HasCompanyQueryFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Company scope of a host-built context (null when built without host options: no filter applies).</summary>
    private readonly ICompanyScope? _companyScope;

    public CrmDbContext(DbContextOptions<CrmDbContext> options)
        : base(options)
    {
        _companyScope = CompanyScopeOptionsExtension.ScopeOf(options);
    }

    /// <summary>Query-filter parameter: true when the context is company-scoped (host options, T04 item 6).</summary>
    private bool CompanyScopeEnforced => _companyScope is not null;

    /// <summary>Query-filter parameter: the scoped company (null = no scope = no rows).</summary>
    private Guid? ScopedCompanyId => _companyScope?.CompanyId;

    public DbSet<Account> Accounts => Set<Account>();

    /// <summary>Npgsql provider with this module's migrations history table.</summary>
    public static DbContextOptionsBuilder<CrmDbContext> Configure(DbContextOptionsBuilder<CrmDbContext> builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema));
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.MapCoreCompanyReference();
        modelBuilder.MapCoreUserReference();
        AccountCodes.MapKeyFunction(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CrmDbContext).Assembly);

        // Every company-owned entity gets the filter here, so that a new one cannot be mapped without it.
        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(static e => typeof(ICompanyOwned).IsAssignableFrom(e.ClrType)).ToList())
        {
            CompanyFilterMethod.MakeGenericMethod(entity.ClrType).Invoke(this, new object[] { modelBuilder });
        }
    }

    /// <summary>
    /// Company query filter (ADR-0004 §3, T04 item 6): on a host-built context only the scoped company's rows are visible,
    /// none without a scope; a context built without host options (seeder, migration bundle) is not filtered.
    /// </summary>
    private void HasCompanyQueryFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ICompanyOwned =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => !CompanyScopeEnforced || (ScopedCompanyId != null && e.CompanyId == ScopedCompanyId));
}
