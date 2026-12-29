using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Profiles;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// The lookups of one account by code or by id read a few pages even for a company that the statistics do not know: PostgreSQL
/// then expects one row, and every index that starts with the company looks as cheap as the right one. Autovacuum is off for
/// the table, so the statistics stay out of date.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed partial class AccountLookupPlanTests
{
    private const string Database = "alias_test_lookup_plan";

    /// <summary>A lookup needs about 4 pages; reading the 15,000 accounts of the company needs more than 300.</summary>
    private const int MaxPages = 20;

    private static readonly Guid HighestId = Guid.Parse("ffffffff-ffff-7fff-bfff-ffffffffffff");

    private readonly PostgresFixture _db;

    public AccountLookupPlanTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-10 the lookups by code and by id never read a whole company that is missing from the statistics, and answer per company")]
    public async Task LookupsReadFewPages()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_lookup_plan");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(Database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(Database), CrmDatabase.Modules, cancellationToken);
        var app = _db.App(Database);
        var admin = _db.Admin(Database);
        await Sql.ExecAsync(admin, "ALTER TABLE crm.accounts SET (autovacuum_enabled = false)");
        await TestData.AccountAsync(app, await TestData.CompanyAsync(app), "FIRST");
        await Sql.ExecAsync(admin, "ANALYZE crm.accounts");

        // Both companies come after ANALYZE. Only the second has the code ONLY-B.
        var company = await TestData.CompanyAsync(app);
        var other = await TestData.CompanyAsync(app);
        await FillAsync(app, company, 15000);
        await FillAsync(app, other, 1000);
        await TestData.AccountAsync(app, other, "ONLY-B");
        var mine = await AccountIdAsync(app, company);
        var foreign = await AccountIdAsync(app, other);

        var role = await AccountsApi.SalesRepRoleAsync(app);
        var user = await AuthData.UserAsync(app, (company, role), (other, role));
        using var capture = new DatabaseQueryCapture(Database, "enable_sort", "FROM crm.accounts");
        await using var host = new CrmHost(app);
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        var failures = new List<string>();

        // 0: as migrated, with the name index last. Then the code index last, all rebuilt, and two small later indexes.
        for (var layout = 0; layout < 5; layout++)
        {
            await ApplyLayoutAsync(admin, layout);
            var suffix = "-" + layout.ToString(CultureInfo.InvariantCulture);

            // By code, API: taken, free, and free after every existing code.
            await CreateAsync(company, "cli-77", HttpStatusCode.Conflict);
            await CreateAsync(company, "AAA" + suffix, HttpStatusCode.Created);
            await CreateAsync(company, "~~~" + suffix, HttpStatusCode.Created);

            // By code, ERP port.
            await UpsertAsync("cli-77", null, AccountUpsertOutcome.Rejected);
            await UpsertAsync("BBB" + suffix, null, AccountUpsertOutcome.Created);
            await UpsertAsync("~~~~" + suffix, null, AccountUpsertOutcome.Created);

            // By id, API and ERP port: found, unknown, and an account of the user's other company.
            await GetAsync(company, mine, HttpStatusCode.OK);
            await GetAsync(company, HighestId, HttpStatusCode.NotFound);
            await GetAsync(company, foreign, HttpStatusCode.NotFound);
            await GetAsync(other, foreign, HttpStatusCode.OK);
            await UpsertAsync("LINKED" + suffix, mine, AccountUpsertOutcome.Updated);
            await UpsertAsync("LINKED" + suffix, foreign, AccountUpsertOutcome.Rejected);

            async Task CreateAsync(Guid owner, string code, HttpStatusCode expected)
            {
                using var response = await AccountsApi.CreateAsync(client, owner, AccountsApi.Body().With("code", code));
                Assert.Equal(expected, response.StatusCode);
                await CheckAsync(layout, "API code " + code);
            }

            async Task GetAsync(Guid owner, Guid id, HttpStatusCode expected)
            {
                using var response = await AccountsApi.GetAsync(client, owner, id);
                Assert.Equal(expected, response.StatusCode);
                await CheckAsync(layout, "API id " + id);
            }

            async Task UpsertAsync(string code, Guid? linked, AccountUpsertOutcome expected)
            {
                Assert.Equal(expected, await UpsertAccountAsync(host, app, company, code, linked));
                await CheckAsync(layout, "ERP " + code + " " + linked);
            }
        }

        // A code of the other company only is free here, and taken there.
        using (var free = await AccountsApi.CreateAsync(client, company, AccountsApi.Body().With("code", "only-b")))
        {
            Assert.Equal(HttpStatusCode.Created, free.StatusCode);
        }

        using (var taken = await AccountsApi.CreateAsync(client, other, AccountsApi.Body().With("code", "only-b")))
        {
            Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        async Task CheckAsync(int layout, string lookup)
        {
            var plans = await CapturedQuery.ReplayAsync(app, capture.Take());
            Assert.NotEmpty(plans);
            foreach (var plan in plans)
            {
                var pages = Buffers().Match(plan);
                Assert.True(pages.Success, plan);
                var read = Number(pages.Groups[1]) + Number(pages.Groups[2]);
                if (read > MaxPages)
                {
                    failures.Add($"layout {layout}, {lookup}: {read} pages\n{plan}");
                }
            }
        }
    }

    /// <summary>The first line of buffers is the total of the plan.</summary>
    [GeneratedRegex(@"Buffers: shared(?: hit=(\d+))?(?: read=(\d+))?")]
    private static partial Regex Buffers();

    private static int Number(Group group) => group.Success ? int.Parse(group.Value, CultureInfo.InvariantCulture) : 0;

    private static async Task ApplyLayoutAsync(string admin, int layout)
    {
        switch (layout)
        {
            case 0:
                break;
            case 1:
                await Sql.ExecAsync(
                    admin,
                    """
                    DROP INDEX crm.ux_accounts_company_id_code;
                    CREATE UNIQUE INDEX ux_accounts_company_id_code ON crm.accounts (company_id, code_key) WHERE code IS NOT NULL;
                    """);
                break;
            case 2:
                await Sql.ExecAsync(admin, "REINDEX TABLE CONCURRENTLY crm.accounts");
                break;
            case 3:
                await Sql.ExecAsync(admin, "CREATE INDEX later_company ON crm.accounts (company_id)");
                break;
            default:
                await Sql.ExecAsync(admin, "DROP INDEX crm.later_company");
                await Sql.ExecAsync(admin, "CREATE INDEX later_country ON crm.accounts (company_id, country_code)");
                break;
        }
    }

    private static Task<int> FillAsync(string app, Guid company, int count) => Sql.ExecAsync(
        app,
        """
        INSERT INTO crm.accounts (id, company_id, name, code, source, created_at, updated_at)
        SELECT uuidv7(), @company, 'Client ' || md5(n::text), 'CLI-' || n, 'manual', now(), now() FROM generate_series(1, @count) n
        """,
        ("company", company),
        ("count", count));

    private static Task<Guid> AccountIdAsync(string app, Guid company) => Sql.ScalarAsync<Guid>(
        app,
        "SELECT id FROM crm.accounts WHERE company_id = @company AND code = 'CLI-500'",
        ("company", company));

    /// <summary>Calls the host's ERP port in a transaction of its own, as a sync does for one record.</summary>
    private static async Task<AccountUpsertOutcome> UpsertAccountAsync(CrmHost host, string app, Guid company, string code, Guid? linked)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var scope = AuditData.Scope(host, company);
        await using var connection = new NpgsqlConnection(app);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var request = new AccountUpsertRequest(
            company,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "F0001",
            linked,
            new[]
            {
                new AccountFieldValue(AccountField.Name, "Client ERP", FieldOwner.Erp),
                new AccountFieldValue(AccountField.Code, code, FieldOwner.Erp)
            });
        var result = await ConnectApi.Service<IAccountUpsertPort>(scope).UpsertAsync(request, transaction, cancellationToken);

        // The rest of the sync page keeps the normal planner settings.
        await using (var setting = new NpgsqlCommand("SHOW enable_sort", connection, transaction))
        {
            Assert.Equal("on", await setting.ExecuteScalarAsync(cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);
        return result.Outcome;
    }
}
