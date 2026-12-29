using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// The update of a versioned record (CRM shared rules §6) on a probe table in its own database: no product table has a version
/// yet. Runs in the non-parallel collection, because it creates a database.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class VersionedWriteTests
{
    private const string Database = "alias_test_m2_version";

    private static bool _created;

    private readonly PostgresFixture _db;

    public VersionedWriteTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "M2 F1 an update with the version read is saved and adds one")]
    public async Task CurrentVersionIsSaved()
    {
        var ct = TestContext.Current.CancellationToken;
        var (company, id) = await SeedAsync(version: 3);
        await using var db = Context(company);

        var opened = await OpenAsync(db, id, 3);
        opened.Record!.Name = "changed";

        Assert.True(await VersionedWrite.TrySaveAsync(db, opened.Record, ct));
        Assert.Equal(4, opened.Record.Version);
        Assert.Equal("changed:4", await StoredAsync(id));
    }

    [Theory(DisplayName = "M2 F1 an update with another version is stale: nothing is loaded for writing")]
    [InlineData(2)]
    [InlineData(4)]
    public async Task OtherVersionIsStale(int version)
    {
        var (company, id) = await SeedAsync(version: 3);
        await using var db = Context(company);

        var opened = await OpenAsync(db, id, version);

        Assert.Null(opened.Record);
        Assert.Equal(VersionedRefusal.Stale, opened.Refusal);
    }

    [Fact(DisplayName = "M2 F1 a record of another company is not found, before the write rule is asked")]
    public async Task ForeignRecordIsNotFound()
    {
        var (_, id) = await SeedAsync(version: 1);
        await using var db = Context(Guid.CreateVersion7());

        var opened = await VersionedWrite.OpenAsync(
            db, db.Probes, id, 1, static _ => throw new InvalidOperationException("asked"), TestContext.Current.CancellationToken);

        Assert.Equal(VersionedRefusal.NotFound, opened.Refusal);
    }

    [Fact(DisplayName = "M2 F1 the write rule is asked before the version is compared")]
    public async Task RuleBeforeVersion()
    {
        var (company, id) = await SeedAsync(version: 1);
        await using var db = Context(company);

        var opened = await VersionedWrite.OpenAsync(
            db, db.Probes, id, 99, static _ => Task.FromResult(false), TestContext.Current.CancellationToken);

        Assert.Equal(VersionedRefusal.Forbidden, opened.Refusal);
    }

    [Fact(DisplayName = "M2 F1 a colleague's update between the read and the save makes the save stale, and writes nothing")]
    public async Task RaceIsStale()
    {
        var ct = TestContext.Current.CancellationToken;
        var (company, id) = await SeedAsync(version: 1);
        await using var mine = Context(company);
        await using var theirs = Context(company);
        var first = (await OpenAsync(mine, id, 1)).Record!;
        var second = (await OpenAsync(theirs, id, 1)).Record!;
        second.Name = "theirs";
        Assert.True(await VersionedWrite.TrySaveAsync(theirs, second, ct));

        first.Name = "mine";

        Assert.False(await VersionedWrite.TrySaveAsync(mine, first, ct));
        Assert.Equal("theirs:2", await StoredAsync(id));
    }

    [Fact(DisplayName = "M2 F1 a row that is no longer visible keeps the exception, which fails closed as 404")]
    public async Task InvisibleRowKeepsTheException()
    {
        var ct = TestContext.Current.CancellationToken;
        var (company, _) = await SeedAsync(version: 1);
        var (_, foreignId) = await SeedAsync(version: 1);
        await using var db = Context(company);

        // A stub with the active company and another company's id: the company in the WHERE clause refuses it.
        var stub = new Probe { Id = foreignId, CompanyId = company, Name = "before", Version = 1 };
        db.Attach(stub);
        stub.Name = "stolen";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => VersionedWrite.TrySaveAsync(db, stub, ct));
        Assert.Equal("before:1", await StoredAsync(foreignId));
    }

    [Fact(DisplayName = "M2 F1 a conflict on another record of the same save is never reported as stale")]
    public async Task OtherEntryKeepsTheException()
    {
        var ct = TestContext.Current.CancellationToken;
        var (company, id) = await SeedAsync(version: 1);
        await using var db = Context(company);
        var record = (await OpenAsync(db, id, 1)).Record!;
        var missing = new Probe { CompanyId = company, Name = "before", Version = 1 };
        db.Attach(missing);
        missing.Name = "changed";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => VersionedWrite.TrySaveAsync(db, record, ct));
    }

    private static Task<VersionedRecord<Probe>> OpenAsync(ProbeContext db, Guid id, int version) =>
        VersionedWrite.OpenAsync(db, db.Probes, id, version, static _ => Task.FromResult(true), TestContext.Current.CancellationToken);

    private async Task<(Guid Company, Guid Id)> SeedAsync(int version)
    {
        if (!_created)
        {
            await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_m2_version");
            await Sql.ExecAsync(
                _db.Admin(Database),
                "CREATE TABLE probes (id uuid PRIMARY KEY, company_id uuid NOT NULL, name text NOT NULL, version integer NOT NULL DEFAULT 1)");
            _created = true;
        }

        var company = Guid.CreateVersion7();
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            _db.Admin(Database),
            "INSERT INTO probes (id, company_id, name, version) VALUES (@id, @company, 'before', @version)",
            ("id", id),
            ("company", company),
            ("version", version));
        return (company, id);
    }

    private Task<string?> StoredAsync(Guid id) =>
        Sql.ScalarAsync<string>(_db.Admin(Database), "SELECT name || ':' || version FROM probes WHERE id = @id", ("id", id));

    private ProbeContext Context(Guid company)
    {
        var builder = new DbContextOptionsBuilder<ProbeContext>();
        builder.UseNpgsql(_db.Admin(Database)).UseCompanyScope(new FixedScope(company));
        return new ProbeContext(builder.Options, company);
    }

    private sealed class Probe : ICompanyOwned, IVersioned
    {
        public Guid Id { get; set; } = Guid.CreateVersion7();

        public Guid CompanyId { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Version { get; set; }
    }

    private sealed class FixedScope : ICompanyScope
    {
        public FixedScope(Guid company)
        {
            CompanyId = company;
        }

        public Guid? CompanyId { get; }
    }

    private sealed class ProbeContext : DbContext
    {
        private readonly Guid _company;

        public ProbeContext(DbContextOptions<ProbeContext> options, Guid company)
            : base(options)
        {
            _company = company;
        }

        public DbSet<Probe> Probes => Set<Probe>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseSnakeCaseNamingConvention();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var probe = modelBuilder.Entity<Probe>();
            probe.ToTable("probes");
            probe.Property(p => p.CompanyId).IsConcurrencyToken();
            probe.HasQueryFilter(p => p.CompanyId == _company);
            probe.IsVersioned();
        }
    }
}
