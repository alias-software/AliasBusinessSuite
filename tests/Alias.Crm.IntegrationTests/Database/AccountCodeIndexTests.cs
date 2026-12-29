using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Profiles;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.Persistence;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// D-40: the application's searches for a code use the unique index. They cannot when the query leaves out the index filter or
/// compares under another collation than the column's; the answers stay right, so only the plan shows it. The plan depends on
/// the data and its statistics, so the test has its own database, filled and analysed, and keeps the planner's settings.
/// Its companies are in the statistics; <see cref="AccountLookupPlanTests"/> covers a company that is not.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class AccountCodeIndexTests
{
    private const string Database = "alias_test_code_plan";

    private readonly PostgresFixture _db;

    public AccountCodeIndexTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-10 D-40 the accounts API and the ERP port look for a code with the unique index on the code key")]
    public async Task CodeSearchUsesTheIndex()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_code_plan");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(Database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(Database), CrmDatabase.Modules, cancellationToken);
        var app = _db.App(Database);
        var company = await TestData.CompanyAsync(app);
        foreach (var owner in new[] { company, await TestData.CompanyAsync(app) })
        {
            await Sql.ExecAsync(
                app,
                """
                INSERT INTO crm.accounts (id, company_id, name, code, source, created_at, updated_at)
                SELECT gen_random_uuid(), @company, 'Client ' || md5(n::text), 'CLI-' || n, 'manual', now(), now()
                FROM generate_series(1, 3000) n
                """,
                ("company", owner));
        }

        await Sql.ExecAsync(_db.Admin(Database), "ANALYZE crm.accounts");
        var user = await AuthData.UserAsync(app, (company, await AccountsApi.SalesRepRoleAsync(app)));
        using var capture = new DatabaseQueryCapture(Database, "casefold");
        await using var host = new CrmHost(app);
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using (var created = await AccountsApi.CreateAsync(client, company, AccountsApi.Body().With("code", "new-api")))
        {
            (await AccountsApi.AssertCreatedAsync(created)).Body.Dispose();
        }

        var api = Assert.Single(capture.Take());

        Assert.Equal(AccountUpsertOutcome.Created, await UpsertAsync(host, app, company, "new-erp"));
        var erp = Assert.Single(capture.Take());

        await AssertUsesTheIndexAsync(app, api);
        await AssertUsesTheIndexAsync(app, erp);
    }

    private static async Task AssertUsesTheIndexAsync(string app, CapturedQuery query)
    {
        var plan = await query.ExplainAsync(app);
        TestContext.Current.TestOutputHelper?.WriteLine(query.Sql + "\n" + plan);
        Assert.Contains(CrmDbContext.AccountCodeIndex, plan, StringComparison.Ordinal);
        Assert.Matches("Index Cond: .*company_id.*code_key", plan);
    }

    /// <summary>Creates an account through the host's ERP port, as a sync does.</summary>
    private static async Task<AccountUpsertOutcome> UpsertAsync(CrmHost host, string app, Guid company, string code)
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
            null,
            new[]
            {
                new AccountFieldValue(AccountField.Name, "Client ERP", FieldOwner.Erp),
                new AccountFieldValue(AccountField.Code, code, FieldOwner.Erp)
            });
        var result = await ConnectApi.Service<IAccountUpsertPort>(scope).UpsertAsync(request, transaction, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result.Outcome;
    }
}
