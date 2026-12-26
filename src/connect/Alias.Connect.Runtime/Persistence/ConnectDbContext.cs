using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Alias.Connect.Runtime.Persistence;

/// <summary>
/// Connect module persistence (schema <c>connect</c>, history table <c>connect.__ef_migrations_connect</c>,
/// ADR-0002/0007). Depends on Core (<c>core.companies</c>) only.
/// </summary>
public sealed class ConnectDbContext : DbContext
{
    public const string Schema = "connect";

    public const string MigrationsHistoryTable = "__ef_migrations_connect";

    /// <summary>Company scope of a host-built context (null when built without host options: no filter applies).</summary>
    private readonly ICompanyScope? _companyScope;

    public ConnectDbContext(DbContextOptions<ConnectDbContext> options)
        : base(options)
    {
        _companyScope = CompanyScopeOptionsExtension.ScopeOf(options);
    }

    /// <summary>Query-filter parameter: true when the context is company-scoped (host options, T04 item 6).</summary>
    private bool CompanyScopeEnforced => _companyScope is not null;

    /// <summary>Query-filter parameter: the scoped company (null = no scope = no rows).</summary>
    private Guid? ScopedCompanyId => _companyScope?.CompanyId;

    public DbSet<Connection> Connections => Set<Connection>();

    public DbSet<ExternalLink> ExternalLinks => Set<ExternalLink>();

    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    public DbSet<SyncWatermark> SyncWatermarks => Set<SyncWatermark>();

    public DbSet<DeadLetter> DeadLetters => Set<DeadLetter>();

    /// <summary>Npgsql provider with this module's migrations history table.</summary>
    public static DbContextOptionsBuilder<ConnectDbContext> Configure(DbContextOptionsBuilder<ConnectDbContext> builder, string connectionString)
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

        modelBuilder.Entity<Connection>(connection =>
        {
            connection.ToTable("connections");
            connection.IsCompanyOwned<Connection, CompanyReference>();
            HasCompanyQueryFilter(connection);
            connection.Property(c => c.AdapterType).HasMaxLength(50);
            connection.Property(c => c.AdapterProfile).HasMaxLength(50);
            connection.Property(c => c.DisplayName).HasMaxLength(200);
            connection.Property(c => c.Settings).HasColumnType("jsonb");
            connection.Property(c => c.SecretReference).HasMaxLength(200);
        });

        modelBuilder.Entity<ExternalLink>(link =>
        {
            link.ToTable("external_links");
            link.IsCompanyOwned<ExternalLink, CompanyReference>();
            HasCompanyQueryFilter(link);
            link.HasCompanyScopedParent<ExternalLink, Connection>(nameof(ExternalLink.ConnectionId));
            link.Property(l => l.ObjectType).HasMaxLength(50);
            link.Property(l => l.ExternalId).HasMaxLength(200);
            link.HasIndex(l => new { l.CompanyId, l.ConnectionId, l.ObjectType, l.ExternalId })
                .IsUnique()
                .HasDatabaseName("ux_external_links_company_connection_object_external_id");
            link.HasIndex(l => new { l.CompanyId, l.AliasObjectId });
        });

        modelBuilder.Entity<SyncRun>(run =>
        {
            run.ToTable("sync_runs", t =>
            {
                t.HasCheckConstraint(
                    "ck_sync_runs_status",
                    "status IN ('running', 'succeeded', 'failed', 'partial', 'interrupted')");
                t.HasCheckConstraint("ck_sync_runs_running_has_lease", "status <> 'running' OR lease_expires_at IS NOT NULL");
                t.HasCheckConstraint("ck_sync_runs_finished_iff_not_running", "(status = 'running') = (finished_at IS NULL)");
                t.HasCheckConstraint(
                    "ck_sync_runs_counters_non_negative",
                    "records_read >= 0 AND records_created >= 0 AND records_updated >= 0 AND records_skipped >= 0 AND records_failed >= 0");
            });
            run.IsCompanyOwned<SyncRun, CompanyReference>();
            HasCompanyQueryFilter(run);
            run.HasCompanyScopedParent<SyncRun, Connection>(nameof(SyncRun.ConnectionId));
            run.Property(r => r.ObjectType).HasMaxLength(50);
            run.Property(r => r.Status).HasMaxLength(16);
            run.Property(r => r.ErrorSummary).HasMaxLength(2000);
            run.HasIndex(r => new { r.ConnectionId, r.ObjectType })
                .IsUnique()
                .HasFilter("status = 'running'")
                .HasDatabaseName("ux_sync_runs_one_running_per_connection_object");
            run.HasIndex(r => new { r.CompanyId, r.StartedAt });
        });

        modelBuilder.Entity<SyncWatermark>(watermark =>
        {
            watermark.ToTable("sync_watermarks");
            watermark.IsCompanyOwned<SyncWatermark, CompanyReference>();
            HasCompanyQueryFilter(watermark);
            watermark.HasCompanyScopedParent<SyncWatermark, Connection>(nameof(SyncWatermark.ConnectionId));
            watermark.Property(w => w.ObjectType).HasMaxLength(50);
            watermark.Property(w => w.ChangeMarker).HasMaxLength(200);
            watermark.HasIndex(w => new { w.CompanyId, w.ConnectionId, w.ObjectType }).IsUnique();
        });

        modelBuilder.Entity<DeadLetter>(deadLetter =>
        {
            deadLetter.ToTable("dead_letters");
            deadLetter.IsCompanyOwned<DeadLetter, CompanyReference>();
            HasCompanyQueryFilter(deadLetter);
            deadLetter.HasCompanyScopedParent<DeadLetter, Connection>(nameof(DeadLetter.ConnectionId));
            deadLetter.HasCompanyScopedParent<DeadLetter, SyncRun>(nameof(DeadLetter.SyncRunId));
            deadLetter.Property(d => d.ObjectType).HasMaxLength(50);
            deadLetter.Property(d => d.ExternalId).HasMaxLength(200);
            deadLetter.Property(d => d.Reason).HasMaxLength(2000);
            deadLetter.Property(d => d.Payload).HasColumnType("jsonb");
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
