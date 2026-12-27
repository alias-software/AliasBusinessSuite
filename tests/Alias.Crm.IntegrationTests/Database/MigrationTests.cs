using Alias.Crm.Host.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>AT-M1-14: the migration bundle on an empty PostgreSQL 18 database; no pending model changes.</summary>
[Collection(SharedProvisioning.Name)]
public sealed class MigrationTests
{
    private readonly PostgresFixture _db;

    public MigrationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-14 host migration bundle provisions roles and applies core connect crm to empty database")]
    public async Task HostMigrationBundleProvisionsRolesAndAppliesCoreConnectCrmToEmptyDatabase()
    {
        // A fresh, empty database (created here, only for this test).
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_empty");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:AliasAdmin"] = _db.Admin("alias_test_empty"),
            ["ConnectionStrings:AliasMigrator"] = _db.Migrator("alias_test_empty"),
            ["AliasDatabase:MigratorPassword"] = _db.Passwords.Migrator,
            ["AliasDatabase:AppPassword"] = _db.Passwords.App,
            ["AliasDatabase:AuditReaderPassword"] = _db.Passwords.AuditReader,
        }).Build();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var provisionOutput = new StringWriter();
        Assert.Equal(0, await DatabaseCommands.RunAsync(["db", "provision-roles"], configuration, provisionOutput, cancellationToken));

        using var firstRun = new StringWriter();
        Assert.Equal(0, await DatabaseCommands.RunAsync(["db", "migrate"], configuration, firstRun, cancellationToken));
        var lines = firstRun.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Collection(
            lines,
            line => Assert.Matches("^core: [0-9]{14}_InitialCore, [0-9]{14}_RevokeDefaultFunctionExecute$", line),
            line => Assert.EndsWith("_InitialConnect", line, StringComparison.Ordinal),
            line => Assert.Matches("^crm: [0-9]{14}_InitialCrm, [0-9]{14}_AccountCodeIgnoresCase, [0-9]{14}_AccountNameOrder$", line));
        Assert.StartsWith("core:", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("connect:", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("crm:", lines[2], StringComparison.Ordinal);

        // One history table per module, in its own schema.
        var migrator = _db.Migrator("alias_test_empty");
        Assert.Equal(2L, await Sql.ScalarAsync<long>(migrator, "SELECT count(*) FROM core.__ef_migrations_core"));
        Assert.Equal(1L, await Sql.ScalarAsync<long>(migrator, "SELECT count(*) FROM connect.__ef_migrations_connect"));
        Assert.Equal(3L, await Sql.ScalarAsync<long>(migrator, "SELECT count(*) FROM crm.__ef_migrations_crm"));
        Assert.Equal(
            ["connect", "core", "crm"],
            await Sql.ColumnAsync(migrator, "SELECT nspname::text FROM pg_namespace WHERE nspowner = 'alias_migrator'::regrole ORDER BY 1"));

        // Second run: nothing pending.
        using var secondRun = new StringWriter();
        Assert.Equal(0, await DatabaseCommands.RunAsync(["db", "migrate"], configuration, secondRun, cancellationToken));
        Assert.Equal("core: up to date|connect: up to date|crm: up to date", string.Join('|', secondRun.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
    }

    [Fact(DisplayName = "AT-M1-14 migration bundle refuses to run as another user")]
    public async Task MigrationBundleRefusesToRunAsAnotherUser()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Core.AspNetCore.Persistence.Database.ModuleMigrator.MigrateAsync(_db.App(), CrmDatabase.Modules, TestContext.Current.CancellationToken));

        Assert.Contains("alias_migrator", exception.Message, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-14 module model has no pending changes and no pending migrations")]
    [InlineData("core")]
    [InlineData("connect")]
    [InlineData("crm")]
    public async Task ModuleModelHasNoPendingChangesAndNoPendingMigrations(string module)
    {
        var definition = Assert.Single(CrmDatabase.Modules, m => m.Name == module);
        await using var context = definition.CreateContext(_db.Migrator());

        Assert.False(context.Database.HasPendingModelChanges(), $"{module}: the model differs from the last migration snapshot");
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }
}
