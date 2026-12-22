using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 3 (T06a M-1): a constraint of <c>crm.accounts</c> that rejects every insert is a systemic fault, even
/// though the CRM port catches it and returns a rejection. The constraint is test-only and lives in a database of its own
/// (never in a migration, never in the shared test database), so the test runs in the serialised provisioning collection.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class SyncSystemicConstraintTests
{
    private const string Database = "alias_test_connect_systemic";

    private readonly PostgresFixture _db;

    public SyncSystemicConstraintTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 an accounts constraint rejecting every insert of a page fails the page instead of dead lettering it")]
    public async Task AnAccountsConstraintRejectingEveryInsertFailsThePage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), $"CREATE DATABASE {Database}");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(Database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(Database), CrmDatabase.Modules, cancellationToken);
        await Sql.ExecAsync(_db.Admin(Database), "ALTER TABLE crm.accounts ADD CONSTRAINT ck_test_reject_every_insert CHECK (false) NOT VALID");

        await using var h = await ConnectHarness.CreateAsync(_db, Database);
        var connection = await h.ConnectionAsync();

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("same database error (23514)", run.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(0, run.RecordsRead);
        Assert.Empty(await h.DeadLettersAsync());
        Assert.Null(await h.WatermarkAsync(connection));
        Assert.Equal(0, await h.AccountCountAsync());
    }
}
