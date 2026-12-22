using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 3 (T06a M-1) and round 4 (L-C): a constraint of <c>crm.accounts</c> that rejects every insert of a page
/// is a systemic fault, even though the CRM port catches it and returns a rejection; a constraint that rejects one record
/// only is a poison record. The constraints are test-only and live in databases of their own (never in a migration,
/// never in the shared test database, dropped after each test), so the tests run in the serialised provisioning
/// collection.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class SyncSystemicConstraintTests : IAsyncDisposable
{
    private readonly PostgresFixture _db;
    private readonly List<string> _databases = [];

    public SyncSystemicConstraintTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 an accounts constraint rejecting every insert of a page fails the page instead of dead lettering it")]
    public async Task AnAccountsConstraintRejectingEveryInsertFailsThePage()
    {
        var database = await DatabaseWithConstraintAsync(
            "alias_test_connect_systemic",
            "ALTER TABLE crm.accounts ADD CONSTRAINT ck_test_reject_every_insert CHECK (false) NOT VALID");

        await using var h = await ConnectHarness.CreateAsync(_db, database);
        var connection = await h.ConnectionAsync();

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("same database error (23514)", run.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(0, run.RecordsRead);
        Assert.Empty(await h.DeadLettersAsync());
        Assert.Null(await h.WatermarkAsync(connection));
        Assert.Equal(0, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-19 an accounts constraint rejecting one record of a page dead letters that record and commits the others")]
    public async Task AnAccountsConstraintRejectingOneRecordDeadLettersItAndCommitsTheOthers()
    {
        var database = await DatabaseWithConstraintAsync(
            "alias_test_connect_one_rejected",
            "ALTER TABLE crm.accounts ADD CONSTRAINT ck_test_reject_one_name CHECK (name <> 'Client fictif 03 (synthétique)') NOT VALID");

        await using var h = await ConnectHarness.CreateAsync(_db, database);
        var connection = await h.ConnectionAsync();

        var run = await h.RunToEndAsync(connection);

        // C0003 is on the first page (C0001–C0005, page size 5) with four records the database accepts.
        Assert.Equal("partial", run.Status);
        Assert.Equal(h.Erp.Customers.Count, run.RecordsRead);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 1, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0003", dead.ExternalId);
        Assert.Equal("constraint:ck_test_reject_one_name", dead.Reason);
        Assert.Equal(h.Erp.Customers.Count - 1, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count - 1, await h.LinkCountAsync(connection));
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var database in _databases)
        {
            await Sql.ExecAsync(_db.Admin(), $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        }
    }

    /// <summary>A provisioned, migrated database of its own with one extra constraint; a leftover from an earlier run is replaced.</summary>
    private async Task<string> DatabaseWithConstraintAsync(string database, string constraintSql)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        await Sql.ExecAsync(_db.Admin(), $"CREATE DATABASE {database}");
        _databases.Add(database);
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(database), CrmDatabase.Modules, cancellationToken);
        await Sql.ExecAsync(_db.Admin(database), constraintSql);
        return database;
    }
}
