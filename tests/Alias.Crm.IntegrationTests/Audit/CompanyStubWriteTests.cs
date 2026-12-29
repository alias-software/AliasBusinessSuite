using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-16 (EF part, security review round 2 F-01): with scope A, a stub entity that carries A's company id but B's
/// account id, attached with <c>Update</c> or <c>Remove</c>, passes the SaveChanges guard (its <c>CompanyId</c> is the
/// scope) — the database must still refuse to touch B's row. <c>CompanyId</c> is a concurrency token, so the UPDATE or
/// DELETE matches no row; over HTTP the result is the same 404 plus one <c>core.company.scope_violation</c> denial as a
/// guard refusal. Round 3 (security P-04): the same for <c>Attach(stub)</c> followed by a property set and for
/// <c>Entry(stub).State = Modified</c>.
/// </summary>
public sealed class CompanyStubWriteTests
{
    private readonly PostgresFixture _db;

    public CompanyStubWriteTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-16 F-01 with scope A an Update or Remove of a stub carrying company A and B's id leaves B's row unchanged")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StubWithOwnCompanyAndForeignIdChangesNothing(bool remove)
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        var stub = AuditData.NewAccount(companyA, foreignId, "Modifié par la société A (stub)");
        if (remove)
        {
            crm.Accounts.Remove(stub);
        }
        else
        {
            crm.Accounts.Update(stub);
        }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => crm.SaveChangesAsync(ct));

        Assert.Equal(1, await Sql.ScalarAsync<long>(
            _db.App(),
            "SELECT count(*) FROM crm.accounts WHERE id = @id AND company_id = @company",
            ("id", foreignId),
            ("company", companyB)));
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
    }

    [Theory(DisplayName = "AT-M1-16 F-01 HTTP a stub carrying company A and B's id returns 404 not-found and writes one scope_violation denial")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StubOverHttpIs404AndAudited(bool remove)
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);

        // The probe builds the stub with the given company: A (the caller's own), not B.
        var probe = new ForeignWriteProbe(foreignId, companyA, remove);
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<IStartupFilter>(probe));
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await client.SendAsync(HttpMethod.Post, ForeignWriteProbe.Path, company: companyA);

        Assert.True(probe.Reached, "the probe endpoint was not reached (authorization or antiforgery refused the request)");
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.NotFound);
        Assert.DoesNotContain(foreignId.ToString("D"), problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
        Assert.Equal(1, await AuditData.AccountCountAsync(_db.App(), foreignId));
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.ScopeViolationAction, user.Id));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(companyA, denial.CompanyId);
        Assert.Equal("Account", denial.ObjectType);
        Assert.Null(denial.ObjectId);
    }

    [Theory(DisplayName = "AT-M1-16 F-01 P-04 with scope A an Attach-then-set or Entry.State = Modified of a stub carrying company A and B's id leaves B's row unchanged")]
    [InlineData(StubWrite.AttachThenSet)]
    [InlineData(StubWrite.EntryModified)]
    public async Task AttachedOrModifiedStubChangesNothing(StubWrite write)
    {
        var ct = TestContext.Current.CancellationToken;
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyA);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        var stub = AuditData.NewAccount(companyA, foreignId, "Modifié par la société A (stub)");
        AuditData.ApplyStubWrite(crm, stub, write);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => crm.SaveChangesAsync(ct));

        Assert.Equal(1, await Sql.ScalarAsync<long>(
            _db.App(),
            "SELECT count(*) FROM crm.accounts WHERE id = @id AND company_id = @company",
            ("id", foreignId),
            ("company", companyB)));
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
    }

    [Theory(DisplayName = "AT-M1-16 F-01 P-04 HTTP an Attach-then-set or Entry.State = Modified stub carrying company A and B's id returns 404 not-found and writes one scope_violation denial")]
    [InlineData(StubWrite.AttachThenSet)]
    [InlineData(StubWrite.EntryModified)]
    public async Task AttachedOrModifiedStubOverHttpIs404AndAudited(StubWrite write)
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var originalName = await AuditData.AccountNameAsync(_db.App(), foreignId);

        var probe = new ForeignWriteProbe(foreignId, companyA, write);
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<IStartupFilter>(probe));
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await client.SendAsync(HttpMethod.Post, ForeignWriteProbe.Path, company: companyA);

        Assert.True(probe.Reached, "the probe endpoint was not reached (authorization or antiforgery refused the request)");
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.NotFound);
        Assert.DoesNotContain(foreignId.ToString("D"), problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), foreignId));
        Assert.Equal(1, await AuditData.AccountCountAsync(_db.App(), foreignId));
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.ScopeViolationAction, user.Id));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(companyA, denial.CompanyId);
        Assert.Equal("Account", denial.ObjectType);
        Assert.Null(denial.ObjectId);
    }
}
