using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Accounts;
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
            connections.Select(id => ConnectContract.CredentialReference(Guid.Parse(id)) + " mock"),
            await Sql.ColumnAsync(app, "SELECT secret_reference || ' ' || adapter_type FROM connect.connections ORDER BY id"));

        // T09a: the ids are fixed, so that a demo setup can name the credential variables without reading the database.
        Assert.Equal(
            ["019ad000-0000-7000-8000-00000000c45a Oasis Démo SA", "019ad000-0000-7000-8000-00000000c71a Atlas Démo SARL"],
            await Sql.ColumnAsync(app, "SELECT x.id::text || ' ' || c.name FROM connect.connections x JOIN core.companies c ON c.id = x.company_id ORDER BY 1"));

        // T09a: 42 instead of 3 for Atlas (more than one page of 25 before any sync); Oasis still has 2.
        Assert.Equal(
            ["Atlas Démo SARL 42", "Oasis Démo SA 2"],
            await Sql.ColumnAsync(app, "SELECT c.name || ' ' || count(*) FROM crm.accounts a JOIN core.companies c ON c.id = a.company_id GROUP BY c.name ORDER BY 1"));

        // Idempotent: the second run changes nothing.
        var again = await SyntheticSeeder.SeedAsync(app, sharedPassword: null, cancellationToken);
        Assert.True(again.AlreadySeeded);
        Assert.Equal(6L, await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM core.users"));
        Assert.Equal(2L, await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM connect.connections"));
        Assert.Equal(44L, await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM crm.accounts"));
    }

    [Fact(DisplayName = "T09a the seeded accounts fill more than one page of the list and are valid, fictitious and free of code conflicts")]
    public async Task SeededAccountsFillMoreThanOnePage()
    {
        const string Database = "alias_test_seed_accounts";
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_seed_accounts");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(Database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(Database), CrmDatabase.Modules, cancellationToken);
        var seeded = await SyntheticSeeder.SeedAsync(_db.App(Database), sharedPassword: null, cancellationToken);
        var reader = Assert.Single(seeded.Users, u => u.UserName == "read.only@demo.alias.example");

        await using var host = new CrmHost(_db.App(Database));
        using var client = host.NewClient();
        await client.LoginOkAsync(new TestUser(Guid.Empty, reader.UserName, reader.GeneratedPassword!));
        var accounts = new List<JsonElement>();
        foreach (var (page, expected) in new[] { (1, AccountEndpoints.DefaultPageSize), (2, 42 - AccountEndpoints.DefaultPageSize) })
        {
            using var response = await client.SendAsync(HttpMethod.Get, $"/api/v1/crm/accounts?page={page}", company: SyntheticSeeder.AtlasCompanyId);
            using var json = await Api.AssertOkJsonAsync(response);
            Assert.Equal(42, json.RootElement.GetProperty("totalCount").GetInt32());
            var items = json.RootElement.GetProperty("items").EnumerateArray().Select(static item => item.Clone()).ToList();
            Assert.Equal(expected, items.Count);
            accounts.AddRange(items);
        }

        Assert.All(accounts, account =>
        {
            var input = new AccountInput(
                Text(account, "name"), Text(account, "code"), Text(account, "ice"), Text(account, "email"),
                Text(account, "phone"), Text(account, "city"), Text(account, "countryCode"));
            Assert.Equal(AccountRules.Normalize(input), input);
            Assert.Empty(AccountRules.Validate(input));
            Assert.Matches(@"\((démo|تجريبي)\)$", input.Name!);
            Assert.EndsWith("@" + SyntheticSeeder.EmailDomain, input.Email, StringComparison.Ordinal);
            Assert.StartsWith("+212 5 00 00 ", input.Phone ?? "+212 5 00 00 ", StringComparison.Ordinal);
        });
        Assert.Equal(accounts.Count, accounts.Select(static a => Text(a, "name")).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(accounts, static a => Text(a, "name")!.Any(static c => c is >= '\u0600' and <= '\u06FF'));
        Assert.Contains(accounts, static a => Text(a, "code") is null);

        // D-40: codes are unique whatever their case, also next to the codes that the mock sync adds. ASCII: no folding question.
        var codes = accounts.Select(static a => Text(a, "code")).OfType<string>()
            .Concat(MockErp.SyntheticV1().Customers.Select(static c => c.Fields[MockErp.Fields.Code]!)).ToList();
        Assert.All(codes, static code => Assert.True(code.All(char.IsAscii), code));
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static string? Text(JsonElement account, string property) => account.GetProperty(property).GetString();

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
