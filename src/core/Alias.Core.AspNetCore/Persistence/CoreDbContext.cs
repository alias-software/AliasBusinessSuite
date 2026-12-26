using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.Audit;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>
/// Core module persistence (schema <c>core</c>, history table <c>core.__ef_migrations_core</c>, ADR-0002):
/// companies, Identity users, memberships, roles, audit events, Data Protection keys and idempotency records.
/// </summary>
public sealed class CoreDbContext : IdentityUserContext<AliasUser, Guid>, IDataProtectionKeyContext
{
    public const string Schema = "core";

    public const string MigrationsHistoryTable = "__ef_migrations_core";

    /// <summary>Company-filtered read view over <c>core.audit_events</c> (the runtime role has no SELECT on the table).</summary>
    public const string AuditReadView = "company_audit_events";

    /// <summary>Company scope of a host-built context (null when built without host options: no filter applies).</summary>
    private readonly ICompanyScope? _companyScope;

    public CoreDbContext(DbContextOptions<CoreDbContext> options)
        : base(options)
    {
        _companyScope = CompanyScopeOptionsExtension.ScopeOf(options);
    }

    /// <summary>Query-filter parameter: true when the context is company-scoped (host options, T04 item 6).</summary>
    private bool CompanyScopeEnforced => _companyScope is not null;

    /// <summary>Query-filter parameter: the scoped company (null = no scope = no rows).</summary>
    private Guid? ScopedCompanyId => _companyScope?.CompanyId;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermissionGrant> RolePermissions => Set<RolePermissionGrant>();

    public DbSet<MembershipRole> MembershipRoles => Set<MembershipRole>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    /// <summary>Npgsql provider with this module's migrations history table. Used by the host, tests and design time.</summary>
    public static DbContextOptionsBuilder<CoreDbContext> Configure(DbContextOptionsBuilder<CoreDbContext> builder, string connectionString)
    {
        ConfigureNpgsql(builder, connectionString);
        return builder;
    }

    /// <summary>Same provider settings on an existing connection (owned by the caller; used by the audit writer).</summary>
    public static void ConfigureNpgsql(DbContextOptionsBuilder builder, System.Data.Common.DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema));
    }

    /// <summary>Same as <see cref="Configure"/> for the non-generic builder of <c>AddDbContext</c>.</summary>
    public static void ConfigureNpgsql(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema));
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Part of the model: applied here so every way of building the context yields the same snake_case schema.
        optionsBuilder.UseSnakeCaseNamingConvention();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.HasDefaultSchema(Schema);

        // Identity tables. The schema version comes from IdentityOptions.Stores.SchemaVersion; leave it at its default
        // (do not set it in the host) so design time, tests and runtime build the same model.
        base.OnModelCreating(builder);

        builder.Entity<AliasUser>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.Id).ValueGeneratedNever();
            user.Property(u => u.DisplayName).HasMaxLength(200);
        });
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        builder.Entity<Company>(company =>
        {
            company.ToTable("companies", t => t.HasCheckConstraint("ck_companies_name_length", "char_length(name) BETWEEN 1 AND 200"));
            company.Property(c => c.Id).ValueGeneratedNever();
            company.Property(c => c.Name).HasMaxLength(200);
        });

        builder.Entity<Membership>(membership =>
        {
            membership.ToTable("memberships");
            membership.IsCompanyOwned<Membership, Company>();

            // No company query filter (allow-list, T04 open question 4): the company-context resolution reads memberships
            // across companies by design. Writes are still guarded (CompanyScopeGuard).
            membership.HasOne<AliasUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
            membership.HasIndex(m => new { m.CompanyId, m.UserId }).IsUnique();
            membership.HasIndex(m => m.UserId);
        });

        builder.Entity<Role>(role =>
        {
            role.ToTable("roles");
            role.Property(r => r.Id).ValueGeneratedNever();
            role.Property(r => r.Name).HasMaxLength(100);
            role.HasIndex(r => r.Name).IsUnique();
        });

        builder.Entity<RolePermissionGrant>(grant =>
        {
            grant.ToTable("role_permissions", t => t.HasCheckConstraint(
                "ck_role_permissions_permission_format",
                "permission ~ '^[a-z][a-z0-9_]*(\\.[a-z][a-z0-9_]*)+$'"));
            grant.HasKey(g => new { g.RoleId, g.Permission });
            grant.Property(g => g.Permission).HasMaxLength(100);
            grant.HasOne<Role>().WithMany().HasForeignKey(g => g.RoleId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MembershipRole>(membershipRole =>
        {
            membershipRole.ToTable("membership_roles");
            membershipRole.IsCompanyOwned<MembershipRole, Company>();

            // No company query filter (allow-list, like Membership above); writes are guarded.
            membershipRole.HasCompanyScopedParent<MembershipRole, Membership>(nameof(MembershipRole.MembershipId));
            membershipRole.HasOne<Role>().WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Restrict);
            membershipRole.HasIndex(r => new { r.MembershipId, r.RoleId }).IsUnique();
            membershipRole.HasIndex(r => r.RoleId);
        });

        builder.Entity<AuditEvent>(audit =>
        {
            // Inserts go to the table; queries go to the company-filtered view (ADR-0006).
            audit.ToTable("audit_events", t => t.HasCheckConstraint(
                "ck_audit_events_outcome",
                "outcome IN ('success', 'denied', 'failed')"));
            audit.ToView(AuditReadView);
            audit.Property(a => a.Id).ValueGeneratedNever();
            audit.Property(a => a.ActorDisplay).HasMaxLength(200);
            audit.Property(a => a.Action).HasMaxLength(100);
            audit.Property(a => a.ObjectType).HasMaxLength(100);
            audit.Property(a => a.ObjectId).HasMaxLength(100);
            audit.Property(a => a.Outcome).HasMaxLength(16);
            audit.Property(a => a.CorrelationId).HasMaxLength(100);
            audit.Property(a => a.ClientIp).HasMaxLength(64);
            audit.Property(a => a.Changes).HasColumnType("jsonb");
            audit.HasIndex(a => new { a.CompanyId, a.OccurredAt });
            audit.HasIndex(a => new { a.CompanyId, a.ObjectId });
        });

        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");

        builder.Entity<IdempotencyRecord>(record =>
        {
            record.ToTable("idempotency_records", t =>
            {
                t.HasCheckConstraint("ck_idempotency_records_fingerprint_sha256", "octet_length(request_fingerprint) = 32");
                t.HasCheckConstraint(
                    "ck_idempotency_records_status_code",
                    "response_status_code IS NULL OR response_status_code BETWEEN 100 AND 599");
            });
            record.IsCompanyOwned<IdempotencyRecord, Company>();
            HasCompanyQueryFilter(record);
            record.HasOne<AliasUser>().WithMany().HasForeignKey(r => r.PrincipalId).OnDelete(DeleteBehavior.Restrict);
            record.Property(r => r.Operation).HasMaxLength(100);
            record.Property(r => r.Key).HasMaxLength(200);
            record.Property(r => r.ResponseHeaders).HasColumnType("jsonb");
            record.HasIndex(r => new { r.CompanyId, r.PrincipalId, r.Operation, r.Key }).IsUnique();
            record.HasIndex(r => r.PrincipalId);
            record.HasIndex(r => r.ExpiresAt);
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
