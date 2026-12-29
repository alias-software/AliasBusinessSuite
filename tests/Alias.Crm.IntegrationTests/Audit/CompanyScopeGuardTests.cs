using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Companies;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-16 (EF part, ADR-0004 §3, T04 item 6): the SaveChanges company guard on every host-resolved context refuses
/// writes of company-owned entities without a scope, with an empty or foreign <c>CompanyId</c>, or with a modified
/// <c>CompanyId</c>, before any SQL is sent; over HTTP the refusal is a 404 plus one <c>core.company.scope_violation</c>
/// denial. Query filters: no scope → no rows, scope A → A's rows only (Membership and MembershipRole excepted). Foreign
/// entities are constructed with the other company's id and attached with <c>Update</c>/<c>Remove</c> — never loaded with
/// <c>IgnoreQueryFilters</c>. The T02 database-trigger test of <c>company_id</c> immutability is unchanged
/// (<c>ConstraintTests</c>).
/// </summary>
public sealed class CompanyScopeGuardTests
{
    private readonly PostgresFixture _db;

    public CompanyScopeGuardTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-16 with scope A an update or delete of a B-owned account attached with Update or Remove is refused before any SQL is sent")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForeignUpdateOrDeleteIsRefusedBeforeSql(bool remove)
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        using var sql = new SqlCommandRecorder(context => ReferenceEquals(context, crm));
        var foreign = AuditData.NewAccount(companyB, foreignId, "Modifié par la société A");
        if (remove)
        {
            crm.Accounts.Remove(foreign);
        }
        else
        {
            crm.Accounts.Update(foreign);
        }

        await Assert.ThrowsAsync<CompanyScopeViolationException>(() => crm.SaveChangesAsync(ct));

        Assert.Empty(sql.Commands);
        Assert.Equal(1, await AuditData.AccountCountAsync(_db.App(), foreignId));
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
    }

    [Theory(DisplayName = "AT-M1-16 an Added company-owned entity with an empty or foreign CompanyId is refused before any SQL is sent")]
    [InlineData("empty")]
    [InlineData("foreign")]
    public async Task AddedWithEmptyOrForeignCompanyIsRefused(string kind)
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        using var sql = new SqlCommandRecorder(context => ReferenceEquals(context, crm));
        var account = AuditData.NewAccount(kind == "empty" ? Guid.Empty : companyB);
        crm.Accounts.Add(account);

        await Assert.ThrowsAsync<CompanyScopeViolationException>(() => crm.SaveChangesAsync(ct));

        Assert.Empty(sql.Commands);
        Assert.Equal(0, await AuditData.AccountCountAsync(_db.App(), account.Id));
    }

    [Fact(DisplayName = "AT-M1-16 a modified CompanyId on a tracked entity is refused by the guard before the database trigger")]
    public async Task ModifiedCompanyIdIsRefusedByTheGuard()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var ownId = await TestData.AccountAsync(_db.App(), companyA);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        var own = await crm.Accounts.SingleAsync(a => a.Id == ownId, ct);
        using var sql = new SqlCommandRecorder(context => ReferenceEquals(context, crm));
        own.CompanyId = companyB;

        await Assert.ThrowsAsync<CompanyScopeViolationException>(() => crm.SaveChangesAsync(ct));

        Assert.Empty(sql.Commands);
        Assert.Equal(1, await Sql.ScalarAsync<long>(
            _db.App(),
            "SELECT count(*) FROM crm.accounts WHERE id = @id AND company_id = @company",
            ("id", ownId),
            ("company", companyA)));
    }

    [Theory(DisplayName = "AT-M1-16 HTTP a cross-company update or delete reaching SaveChanges returns 404 not-found, sends no SQL and writes one scope_violation denial")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CrossCompanyWriteOverHttpIs404AndAudited(bool remove)
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);
        var probe = new ForeignWriteProbe(foreignId, companyB, remove);
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<IStartupFilter>(probe));
        using var sql = new SqlCommandRecorder(context => context is not null && probe.Contexts.Contains(context));
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await client.SendAsync(HttpMethod.Post, ForeignWriteProbe.Path, company: companyA);

        Assert.True(probe.Reached, "the probe endpoint was not reached (authorization or antiforgery refused the request)");
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.NotFound);
        Assert.DoesNotContain(foreignId.ToString("D"), problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(sql.Commands);
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.ScopeViolationAction, user.Id));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(companyA, denial.CompanyId);
    }

    [Theory(DisplayName = "AT-M1-16 DI the guard is on the host-resolved context: without a company scope company-owned writes are refused")]
    [InlineData("core")]
    [InlineData("crm")]
    [InlineData("connect")]
    public async Task WithoutScopeCompanyOwnedWritesAreRefused(string module)
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var principal = await TestData.UserAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyId: null);
        var (context, id, count) = AddCompanyOwned(scope.ServiceProvider, module, company, principal);
        using var sql = new SqlCommandRecorder(c => ReferenceEquals(c, context));

        await Assert.ThrowsAsync<CompanyScopeViolationException>(() => context.SaveChangesAsync(ct));

        Assert.Empty(sql.Commands);
        Assert.Equal(0, await count(id));
    }

    [Theory(DisplayName = "AT-M1-16 DI with scope A an A-owned write succeeds on the host-resolved context (guard does not over-block)")]
    [InlineData("core")]
    [InlineData("crm")]
    [InlineData("connect")]
    public async Task WithScopeOwnCompanyWritesSucceed(string module)
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var principal = await TestData.UserAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var (context, id, count) = AddCompanyOwned(scope.ServiceProvider, module, company, principal);
        using var sql = new SqlCommandRecorder(c => ReferenceEquals(c, context));

        await context.SaveChangesAsync(ct);

        Assert.NotEmpty(sql.Commands);
        Assert.Equal(1, await count(id));
    }

    [Fact(DisplayName = "AT-M1-16 DI Core, CRM and Connect contexts of one scope share one connection and ICompanyScope follows the company context")]
    public async Task ContextsShareOneConnectionAndScopeFollowsCompanyContext()
    {
        var company = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var companyScope = services.GetRequiredService<ICompanyScope>();

        var core = services.GetRequiredService<CoreDbContext>().Database.GetDbConnection();
        Assert.Same(core, services.GetRequiredService<CrmDbContext>().Database.GetDbConnection());
        Assert.Same(core, services.GetRequiredService<ConnectDbContext>().Database.GetDbConnection());

        Assert.Null(companyScope.CompanyId);
        services.GetRequiredService<CompanyContext>().Activate(company, Array.Empty<string>());
        Assert.Equal(company, companyScope.CompanyId);

        using var other = host.Services.CreateScope();
        Assert.NotSame(core, other.ServiceProvider.GetRequiredService<CoreDbContext>().Database.GetDbConnection());
        Assert.Null(other.ServiceProvider.GetRequiredService<ICompanyScope>().CompanyId);
    }

    [Fact(DisplayName = "AT-M1-16 query filters: without a company scope no company-owned rows are returned (accounts, connections, idempotency records)")]
    public async Task WithoutScopeFiltersReturnNoRows()
    {
        var ct = TestContext.Current.CancellationToken;
        var (account, connection, record) = await SeedOneOfEachAsync(await TestData.CompanyAsync(_db.App()));
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyId: null);
        var services = scope.ServiceProvider;

        Assert.Empty(await services.GetRequiredService<CrmDbContext>().Accounts.Where(a => a.Id == account).ToListAsync(ct));
        Assert.Empty(await services.GetRequiredService<ConnectDbContext>().Connections.Where(c => c.Id == connection).ToListAsync(ct));
        Assert.Empty(await services.GetRequiredService<CoreDbContext>().IdempotencyRecords.Where(r => r.Id == record).ToListAsync(ct));
    }

    [Fact(DisplayName = "AT-M1-16 query filters: with scope A only A's rows are returned (accounts, connections, idempotency records)")]
    public async Task WithScopeFiltersReturnOnlyOwnRows()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var a = await SeedOneOfEachAsync(companyA);
        var b = await SeedOneOfEachAsync(companyB);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var services = scope.ServiceProvider;

        var accounts = await services.GetRequiredService<CrmDbContext>().Accounts
            .Where(x => x.Id == a.Account || x.Id == b.Account).Select(x => x.Id).ToListAsync(ct);
        var connections = await services.GetRequiredService<ConnectDbContext>().Connections
            .Where(x => x.Id == a.Connection || x.Id == b.Connection).Select(x => x.Id).ToListAsync(ct);
        var records = await services.GetRequiredService<CoreDbContext>().IdempotencyRecords
            .Where(x => x.Id == a.Record || x.Id == b.Record).Select(x => x.Id).ToListAsync(ct);

        Assert.Equal(new[] { a.Account }, accounts);
        Assert.Equal(new[] { a.Connection }, connections);
        Assert.Equal(new[] { a.Record }, records);
    }

    [Fact(DisplayName = "AT-M1-16 memberships are on the query-filter allow-list: company-context resolution still reads them across companies")]
    public async Task MembershipsAreReadableAcrossCompanies()
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, reader));
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyId: null);
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        Assert.Equal(2, await core.Memberships.CountAsync(m => m.UserId == user.Id, ct));
        Assert.Equal(2, await core.MembershipRoles.CountAsync(r => r.CompanyId == companyA || r.CompanyId == companyB, ct));
    }

    private async Task<(Guid Account, Guid Connection, Guid Record)> SeedOneOfEachAsync(Guid company)
    {
        var principal = await TestData.UserAsync(_db.App());
        return (
            await TestData.AccountAsync(_db.App(), company),
            await TestData.ConnectionAsync(_db.App(), company),
            await AuditData.IdempotencyRecordAsync(_db.App(), company, principal));
    }

    /// <summary>Adds one new company-owned entity of the module to its host-resolved context (not saved).</summary>
    private (DbContext Context, Guid Id, Func<Guid, Task<long>> Count) AddCompanyOwned(
        IServiceProvider services,
        string module,
        Guid company,
        Guid principal)
    {
        switch (module)
        {
            case "core":
                {
                    var core = services.GetRequiredService<CoreDbContext>();
                    var record = new IdempotencyRecord
                    {
                        Id = Guid.CreateVersion7(),
                        CompanyId = company,
                        PrincipalId = principal,
                        Operation = "t04.test",
                        Key = "key-" + Guid.CreateVersion7().ToString("N"),
                        RequestFingerprint = new byte[32],
                        CreatedAt = AuditData.SyntheticNow,
                        ExpiresAt = AuditData.SyntheticNow.AddDays(1),
                    };
                    core.IdempotencyRecords.Add(record);
                    return (core, record.Id, id => CountAsync("SELECT count(*) FROM core.idempotency_records WHERE id = @id", id));
                }

            case "crm":
                {
                    var crm = services.GetRequiredService<CrmDbContext>();
                    var account = AuditData.NewAccount(company);
                    crm.Accounts.Add(account);
                    return (crm, account.Id, id => CountAsync("SELECT count(*) FROM crm.accounts WHERE id = @id", id));
                }

            case "connect":
                {
                    var connect = services.GetRequiredService<ConnectDbContext>();
                    var connection = new Connection
                    {
                        Id = Guid.CreateVersion7(),
                        CompanyId = company,
                        AdapterType = "mock",
                        AdapterProfile = "mock-v1",
                        DisplayName = "Mock ERP (T04)",
                        IsEnabled = true,
                        CreatedAt = AuditData.SyntheticNow,
                        UpdatedAt = AuditData.SyntheticNow,
                    };
                    connect.Connections.Add(connection);
                    return (connect, connection.Id, id => CountAsync("SELECT count(*) FROM connect.connections WHERE id = @id", id));
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(module), module, "Unknown module.");
        }
    }

    private async Task<long> CountAsync(string sql, Guid id) => await Sql.ScalarAsync<long>(_db.App(), sql, ("id", id));
}
