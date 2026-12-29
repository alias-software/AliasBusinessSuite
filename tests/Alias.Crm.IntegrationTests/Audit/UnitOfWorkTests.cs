using System.Net;
using Alias.Core.Audit;
using Alias.Core.Companies;
using Alias.Core.Domain;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-08 (T04 item 2, code review round 2 M-1): the request unit of work — no nested transactions; a transaction left
/// open when the DI scope ends is rolled back (no account, no audit row); two units of work in sequence on the same
/// context both persist; an exception thrown after <c>SaveChanges</c> inside a unit of work during an HTTP request leaves
/// no row.
/// </summary>
public sealed class UnitOfWorkTests
{
    private readonly PostgresFixture _db;

    public UnitOfWorkTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-08 M-1 a nested BeginAsync on an open unit of work throws")]
    public async Task NestedBeginThrows()
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await unitOfWork.BeginAsync(ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginAsync(ct));
        await unitOfWork.RollbackAsync(ct);
    }

    [Fact(DisplayName = "AT-M1-08 M-1 Begin, SaveChanges, Append and the scope disposed without Rollback leave no account and no audit row")]
    public async Task ScopeDisposedWithoutRollbackLeavesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var objectId = "t04-uow-dispose-" + Guid.CreateVersion7().ToString("N");
        var account = AuditData.NewAccount(company);
        await using var host = new CrmHost(_db.App());
        using (var scope = AuditData.Scope(host, company))
        {
            var services = scope.ServiceProvider;
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            var crm = services.GetRequiredService<CrmDbContext>();

            await unitOfWork.BeginAsync(ct);
            crm.Accounts.Add(account);
            await crm.SaveChangesAsync(ct);
            await services.GetRequiredService<IAuditWriter>().AppendAsync(Entry(company, objectId), ct);
        }

        Assert.Equal(0, await AuditData.AccountCountAsync(_db.App(), account.Id));
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), objectId: objectId));
    }

    [Fact(DisplayName = "AT-M1-08 M-1 two units of work in sequence on the same context in one scope both persist")]
    public async Task TwoUnitsOfWorkInSequenceBothPersist()
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var first = AuditData.NewAccount(company, name: "Premier compte T04");
        var second = AuditData.NewAccount(company, name: "Second compte T04");
        var objectIds = new[] { "t04-uow-seq-1-" + first.Id.ToString("N"), "t04-uow-seq-2-" + second.Id.ToString("N") };
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var crm = services.GetRequiredService<CrmDbContext>();
        var audit = services.GetRequiredService<IAuditWriter>();

        var accounts = new[] { first, second };
        for (var i = 0; i < accounts.Length; i++)
        {
            await unitOfWork.BeginAsync(ct);
            crm.Accounts.Add(accounts[i]);
            await crm.SaveChangesAsync(ct);
            await audit.AppendAsync(Entry(company, objectIds[i]), ct);
            await unitOfWork.CommitAsync(ct);
        }

        Assert.Equal(1, await AuditData.AccountCountAsync(_db.App(), first.Id));
        Assert.Equal(1, await AuditData.AccountCountAsync(_db.App(), second.Id));
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectIds[0]));
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectIds[1]));
    }

    [Fact(DisplayName = "AT-M1-08 M-1 HTTP an exception after SaveChanges inside a unit of work leaves no account and no audit row")]
    public async Task HttpExceptionAfterSaveChangesLeavesNothing()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        var probe = new ThrowingUnitOfWorkProbe();
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<IStartupFilter>(probe));
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await client.SendAsync(HttpMethod.Post, ThrowingUnitOfWorkProbe.Path, company: company);

        Assert.True(probe.SavedAccountId is not null, "the probe did not reach SaveChanges");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, await AuditData.AccountCountAsync(_db.App(), probe.SavedAccountId!.Value));
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), objectId: ThrowingUnitOfWorkProbe.ObjectIdOf(probe.SavedAccountId.Value)));
    }

    private static AuditEntry Entry(Guid company, string objectId) =>
        new("t04.test.changed", AuditOutcomes.Success, Guid.CreateVersion7(), "t04.uow@demo.alias.example", company, "test", objectId);

    /// <summary>
    /// Test-only endpoint (same pre-selection technique as <see cref="ForeignWriteProbe"/>): inside a unit of work it adds an
    /// account of the active company, saves it, appends its audit row, then throws before committing.
    /// </summary>
    private sealed class ThrowingUnitOfWorkProbe : IStartupFilter
    {
        public const string Path = "/api/v1/t04-probe/uow-throw";

        private static readonly string[] PostOnly = { "POST" };

        public Guid? SavedAccountId { get; private set; }

        public static string ObjectIdOf(Guid accountId) => "t04-uow-http-" + accountId.ToString("N");

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            var endpoint = new Endpoint(
                HandleAsync,
                new EndpointMetadataCollection(new AuthorizeAttribute("crm.accounts.read"), new HttpMethodMetadata(PostOnly)),
                "T04 unit-of-work throw probe");
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase))
                {
                    context.SetEndpoint(endpoint);
                }

                return nextMiddleware(context);
            });
            next(app);
        };

        private async Task HandleAsync(HttpContext http)
        {
            var services = http.RequestServices;
            var company = services.GetRequiredService<ICompanyScope>().CompanyId!.Value;
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            var crm = services.GetRequiredService<CrmDbContext>();
            var account = AuditData.NewAccount(company);

            await unitOfWork.BeginAsync(http.RequestAborted);
            crm.Accounts.Add(account);
            await crm.SaveChangesAsync(http.RequestAborted);
            await services.GetRequiredService<IAuditWriter>().AppendAsync(Entry(company, ObjectIdOf(account.Id)), http.RequestAborted);
            SavedAccountId = account.Id;
            throw new InvalidOperationException("T04 probe: failure after SaveChanges, before Commit.");
        }
    }
}
