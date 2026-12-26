using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// D-40: the case rule of account codes does not depend on the locale of the database. In the Turkish database
/// <c>lower('I')</c> is a dotless i, and in the <c>C</c> database <c>lower</c> does nothing to an e acute, so a rule built on
/// the default collation fails here.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class AccountCodeLocaleTests
{
    private const string Turkish = "alias_test_d40_turkish";

    private const string CLocale = "alias_test_d40_c";

    private readonly PostgresFixture _db;

    public AccountCodeLocaleTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-10 D-40 the case rule is the same in a database with a Turkish or a C locale")]
    [InlineData(Turkish)]
    [InlineData(CLocale)]
    public async Task CaseRuleDoesNotDependOnTheDatabaseLocale(string database)
    {
        await CreateAsync(database);
        var app = _db.App(database);
        var failures = new List<string>();
        foreach (var row in AccountCodeCases.SameCode())
        {
            var (label, first, second) = row.Data;
            if (!await AccountCodeCases.DatabaseRefusesAsync(app, first, second))
            {
                failures.Add("SQL stored both: " + label);
            }
        }

        foreach (var row in AccountCodeCases.DifferentCodes())
        {
            var (label, first, second) = row.Data;
            if (await AccountCodeCases.DatabaseRefusesAsync(app, first, second))
            {
                failures.Add("SQL refused two codes: " + label);
            }
        }

        foreach (var (label, first, second) in AccountCodeCases.Ambiguous)
        {
            if (await AccountCodeCases.DatabaseRefusesAsync(app, first, second)
                != await AccountCodeCases.DatabaseRefusesAsync(_db.App(), first, second))
            {
                failures.Add("SQL answers differently from the default locale: " + label);
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        // The same through the API of a host on this database.
        var company = await TestData.CompanyAsync(app);
        var user = await AuthData.UserAsync(app, (company, await T05.SalesRepRoleAsync(app)));

        // Test data only: AuthData upper-cases the login with the database locale, Identity with the invariant culture.
        await Sql.ExecAsync(
            app,
            "UPDATE core.users SET normalized_user_name = upper(user_name COLLATE \"C\"), normalized_email = upper(email COLLATE \"C\") WHERE id = @id",
            ("id", user.Id));
        await using var host = new CrmHost(app);
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        foreach (var (first, second) in new[] { ("CLI-1", "cli-1"), ("\u00C91", "e\u03011") })
        {
            using var created = await T05.CreateAsync(client, company, T05.Body().With("code", first));
            (await T05.AssertCreatedAsync(created)).Body.Dispose();

            using var duplicate = await T05.CreateAsync(client, company, T05.Body().With("code", second));
            using var problem = await Api.AssertProblemAsync(duplicate, T05Contract.Problems.DuplicateCode);
        }
    }

    private async Task CreateAsync(string database)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        switch (database)
        {
            case Turkish:
                await Sql.ExecAsync(
                    _db.Admin(),
                    "CREATE DATABASE alias_test_d40_turkish TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'tr-TR' LOCALE 'C'");

                // The premise: this database really has Turkish case rules.
                Assert.Equal("\u0131", await Sql.ScalarAsync<string>(_db.Admin(database), "SELECT lower('I')"));
                break;
            case CLocale:
                await Sql.ExecAsync(
                    _db.Admin(),
                    "CREATE DATABASE alias_test_d40_c TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER libc LOCALE 'C'");
                Assert.Equal("\u00C9", await Sql.ScalarAsync<string>(_db.Admin(database), "SELECT lower(@t::text)", ("t", "\u00C9")));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(database), database, "Unknown database.");
        }

        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(database), CrmDatabase.Modules, cancellationToken);
    }
}
