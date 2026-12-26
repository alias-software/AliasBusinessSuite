using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Seed;
using Microsoft.AspNetCore.Identity;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>AT-M1-14 (seeder): synthetic tenant, companies A/B, users per role, catalogue, mock connections, accounts.</summary>
[Collection(SharedProvisioning.Name)]
public sealed class SeederTests
{
    private readonly PostgresFixture _db;

    public SeederTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-14 seeder creates synthetic companies users per role connections and accounts once")]
    public async Task SeederCreatesSyntheticCompaniesUsersPerRoleConnectionsAndAccountsOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_seed");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin("alias_test_seed"), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator("alias_test_seed"), CrmDatabase.Modules, cancellationToken);
        var app = _db.App("alias_test_seed");

        var result = await SyntheticSeeder.SeedAsync(app, sharedPassword: null, cancellationToken);

        Assert.False(result.AlreadySeeded);
        Assert.Equal(
            ["Atlas Démo SARL", "Oasis Démo SA"],
            await Sql.ColumnAsync(app, "SELECT name FROM core.companies ORDER BY name"));
        Assert.Equal(
            ["ReadOnly", "SalesManager", "SalesRep", "TenantAdmin"],
            await Sql.ColumnAsync(app, "SELECT name::text FROM core.roles ORDER BY name"));
        Assert.Equal(
            ["ReadOnly crm.accounts.read",
             "SalesManager connect.sync.run", "SalesManager crm.accounts.create", "SalesManager crm.accounts.read",
             "SalesRep crm.accounts.create", "SalesRep crm.accounts.read",
             "TenantAdmin connect.sync.run", "TenantAdmin core.audit.read", "TenantAdmin core.users.manage",
             "TenantAdmin crm.accounts.create", "TenantAdmin crm.accounts.read"],
            await Sql.ColumnAsync(app, "SELECT r.name || ' ' || p.permission FROM core.role_permissions p JOIN core.roles r ON r.id = p.role_id ORDER BY 1"));

        // Every M1 role is held by at least one user, and one user is a member of both companies.
        Assert.Equal(
            ["ReadOnly", "SalesManager", "SalesRep", "TenantAdmin"],
            await Sql.ColumnAsync(app, "SELECT DISTINCT r.name::text FROM core.membership_roles mr JOIN core.roles r ON r.id = mr.role_id ORDER BY 1"));
        Assert.Contains(
            "multi.company@demo.alias.example",
            await Sql.ColumnAsync(app, "SELECT u.user_name FROM core.users u JOIN core.memberships m ON m.user_id = u.id GROUP BY u.user_name HAVING count(*) = 2"));
        Assert.All(result.Users, user => Assert.EndsWith("@" + SyntheticSeeder.EmailDomain, user.UserName, StringComparison.Ordinal));

        // Generated passwords are shown once and verify against the stored Identity hash; nothing in plaintext.
        var admin = Assert.Single(result.Users, u => u.UserName == "tenant.admin@demo.alias.example");
        Assert.NotNull(admin.GeneratedPassword);
        var hash = await Sql.ScalarAsync<string>(app, "SELECT password_hash FROM core.users WHERE user_name = @u", ("u", admin.UserName));
        Assert.NotNull(hash);
        Assert.DoesNotContain(admin.GeneratedPassword, hash, StringComparison.Ordinal);
        Assert.Equal(
            PasswordVerificationResult.Success,
            new PasswordHasher<Core.Identity.AliasUser>().VerifyHashedPassword(null!, hash, admin.GeneratedPassword));

        // T06b (F5): every seeded connection references the credential bound to its own id.
        var connections = await Sql.ColumnAsync(app, "SELECT id::text FROM connect.connections ORDER BY id");
        Assert.Equal(2, connections.Count);
        Assert.Equal(
            connections.Select(id => T06bContract.CredentialReference(Guid.Parse(id)) + " mock"),
            await Sql.ColumnAsync(app, "SELECT secret_reference || ' ' || adapter_type FROM connect.connections ORDER BY id"));
        Assert.Equal(5L, await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM crm.accounts"));

        // Idempotent: the second run changes nothing.
        var again = await SyntheticSeeder.SeedAsync(app, sharedPassword: null, cancellationToken);
        Assert.True(again.AlreadySeeded);
        Assert.Equal(6L, await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM core.users"));
    }

    [Fact(DisplayName = "AT-M1-14 seeder refuses non dev databases and non app roles")]
    public async Task SeederRefusesNonDevDatabasesAndNonAppRoles()
    {
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_crm_production_probe");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin("alias_crm_production_probe"), _db.Passwords, TestContext.Current.CancellationToken);

        var wrongDatabase = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SyntheticSeeder.SeedAsync(_db.App("alias_crm_production_probe"), null, TestContext.Current.CancellationToken));
        Assert.Contains("Refusing to seed", wrongDatabase.Message, StringComparison.Ordinal);

        var wrongRole = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SyntheticSeeder.SeedAsync(_db.Migrator(), null, TestContext.Current.CancellationToken));
        Assert.Contains("alias_app", wrongRole.Message, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-14 seeder accepts only alias_test, alias_test_*, alias_dev_* and alias_demo_* databases")]
    [InlineData("alias_test", true)]
    [InlineData("alias_test_seed", true)]
    [InlineData("alias_dev_crm", true)]
    [InlineData("alias_demo_m1", true)]
    [InlineData("alias_testprod", false)]
    [InlineData("alias_test_", false)]
    [InlineData("alias_dev_", false)]
    [InlineData("alias_development", false)]
    [InlineData("alias_crm", false)]
    [InlineData("postgres", false)]
    public void SeederAcceptsOnlyDevDemoAndTestDatabases(string database, bool allowed)
    {
        Assert.Equal(allowed, SyntheticSeeder.IsAllowedDatabase(database));
    }

    [Theory(DisplayName = "AT-M1-14 seeder rejects a shared password that violates the login policy")]
    [InlineData("Short1!a")]
    [InlineData("alllowercase1!")]
    [InlineData("ALLUPPERCASE1!")]
    [InlineData("NoDigitsHere!!")]
    [InlineData("NoSymbols12345")]
    [InlineData("ÉÉÉÉÉÉ-abc12x")] // upper-case only non-ASCII (Identity: no upper-case letter)
    [InlineData("MOTDEPASSE-é12")] // lower-case only non-ASCII
    [InlineData("Motdepasse-١٢٣")] // digits only Arabic-Indic (Identity: no digit)
    public async Task SeederRejectsSharedPasswordViolatingPolicy(string password)
    {
        // Checked before any database access: the connection string is never used.
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            SyntheticSeeder.SeedAsync("Host=invalid.invalid;Database=alias_test_unused", password, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(password, exception.Message, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-14 seeder accepts a shared password that meets the login policy")]
    [InlineData("Synthetic-Demo-2026")]
    [InlineData("Motdepasse12é")] // Identity counts a non-ASCII letter as non-alphanumeric
    [InlineData("ABCDEFGHIJKa1!")]
    public void SeederAcceptsSharedPasswordMeetingPolicy(string password)
    {
        Assert.Null(Record.Exception(() => SyntheticSeeder.EnsurePasswordPolicy(password)));
    }
}
