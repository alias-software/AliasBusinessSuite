using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Identity.Persistence;
using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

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

    private static readonly ValueConverter<AccountSource, string> AccountSourceConverter = new(
        source => source == AccountSource.Erp ? "erp" : "manual",
        value => value == "erp" ? AccountSource.Erp : AccountSource.Manual);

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

        modelBuilder.Entity<Account>(account =>
        {
            account.ToTable("accounts", t =>
            {
                t.HasCheckConstraint("ck_accounts_name_length", "char_length(name) BETWEEN 2 AND 200");
                t.HasCheckConstraint("ck_accounts_code_length", "code IS NULL OR char_length(code) BETWEEN 1 AND 30");
                t.HasCheckConstraint("ck_accounts_ice_format", "ice ~ '^[0-9]{15}$'");
                t.HasCheckConstraint("ck_accounts_country_code_format", "country_code ~ '^[A-Z]{2}$'");
                t.HasCheckConstraint("ck_accounts_source", "source IN ('manual', 'erp')");
            });
            account.IsCompanyOwned<Account, CompanyReference>();
            HasCompanyQueryFilter(account);
            account.Property(a => a.Name).HasMaxLength(200);
            account.Property(a => a.Code).HasMaxLength(30);

            // No length limit: a folded code can be longer than the code.
            account.Property<string>(AccountCodes.KeyProperty)
                .HasColumnType("text")
                .UseCollation("C")
                .HasComputedColumnSql(AccountCodes.KeySql, stored: true)
                .IsRequired(false);
            account.Property(a => a.Ice).HasColumnType("text");
            account.Property(a => a.Email).HasMaxLength(254);
            account.Property(a => a.Phone).HasMaxLength(30);
            account.Property(a => a.City).HasMaxLength(100);
            account.Property(a => a.CountryCode).HasColumnType("char(2)").HasDefaultValue("MA");
            account.Property(a => a.Source).HasConversion(AccountSourceConverter).HasMaxLength(16);
            account.HasOne<UserReference>().WithMany().HasForeignKey(a => a.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            account.HasOne<UserReference>().WithMany().HasForeignKey(a => a.UpdatedBy).OnDelete(DeleteBehavior.Restrict);
            account.HasIndex(nameof(Account.CompanyId), AccountCodes.KeyProperty)
                .IsUnique()
                .HasFilter("code IS NOT NULL")
                .HasDatabaseName(AccountCodeIndex);

            // The order of the account list. A null keeps the column's collation (Npgsql's signature does not say it accepts one).
            account.HasIndex(a => new { a.CompanyId, a.Name, a.Id }).UseCollation(null!, AccountNames.OrderCollation, null!);
        });
    }

    /// <summary>
    /// Company query filter (ADR-0004 §3, T04 item 6): on a host-built context only the scoped company's rows are visible,
    /// none without a scope; a context built without host options (seeder, migration bundle) is not filtered.
    /// </summary>
    private void HasCompanyQueryFilter<TEntity>(EntityTypeBuilder<TEntity> entity)
        where TEntity : class, ICompanyOwned =>
        entity.HasQueryFilter(e => !CompanyScopeEnforced || (ScopedCompanyId != null && e.CompanyId == ScopedCompanyId));
}
