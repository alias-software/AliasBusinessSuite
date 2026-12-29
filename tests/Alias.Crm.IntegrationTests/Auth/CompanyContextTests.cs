using System.Net;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-06 (T03 part — company context, ADR-0004): the <c>X-Alias-Company</c> header is validated against the user's
/// current memberships on every request; a non-member company is refused with 403 and an audited denial; permissions
/// follow the active company. (Cross-company account reads/lists and body <c>company_id</c> are T05.)
/// </summary>
public sealed class CompanyContextTests
{
    private readonly PostgresFixture _db;

    public CompanyContextTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-06 header naming a company the user is not a member of returns 403 and audits the denial")]
    public async Task NonMemberCompanyHeaderIsForbiddenAndAudited()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using (var own = await client.MeAsync(companyA))
        {
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        }

        using (var foreign = await client.MeAsync(companyB))
        {
            using var problem = await Api.AssertProblemAsync(foreign, AuthContract.Problems.CompanyDenied);
        }

        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), user.Id, companyB, "denied"));
        Assert.Equal(0, await AuthData.AuditCountAsync(_db.Admin(), user.Id, companyA, "denied"));
    }

    [Fact(DisplayName = "AT-M1-06 header naming a non-existent company is refused exactly like a foreign company and audited")]
    public async Task NonExistentCompanyHeaderIsForbiddenAndAudited()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        var unknown = Guid.CreateVersion7();
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var foreign = await client.MeAsync(companyB);
        using var missing = await client.MeAsync(unknown);

        // Same status and same problem body: the response does not reveal whether the company exists.
        using var foreignProblem = await Api.AssertProblemAsync(foreign, AuthContract.Problems.CompanyDenied);
        using var missingProblem = await Api.AssertProblemAsync(missing, AuthContract.Problems.CompanyDenied);
        Assert.Equal(
            foreignProblem.RootElement.GetProperty("title").GetString(),
            missingProblem.RootElement.GetProperty("title").GetString());
        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), user.Id, unknown, "denied"));
    }

    [Fact(DisplayName = "AT-M1-06 a state-changing request naming a non-member company is refused with 403 audited and no change")]
    public async Task NonMemberCompanyOnStateChangeIsForbidden()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (companyA, manager));
        var targetInB = await AuthData.UserAsync(_db.App(), (companyB, reader));
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), targetInB.Id);
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(admin);

        using (var response = await client.RevokeSessionsAsync(targetInB.Id, companyB))
        {
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.CompanyDenied);
        }

        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), targetInB.Id));
        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), admin.Id, companyB, "denied"));
        Assert.Equal(0, await AuthData.AuditCountAsync(_db.Admin(), admin.Id, null, "success", targetInB.Id.ToString("D")));
    }

    [Fact(DisplayName = "AT-M1-06 multi-company user permissions follow the active company")]
    public async Task MultiCompanyPermissionsFollowActiveCompany()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage", "crm.accounts.read");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var multi = await AuthData.UserAsync(_db.App(), (companyA, manager), (companyB, reader));
        var target = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(multi);

        using (var inB = await client.RevokeSessionsAsync(target.Id, companyB))
        {
            using var problem = await Api.AssertProblemAsync(inB, AuthContract.Problems.Forbidden);
        }

        using (var inA = await client.RevokeSessionsAsync(target.Id, companyA))
        {
            Assert.Equal(HttpStatusCode.NoContent, inA.StatusCode);
        }

        Assert.Equal(
            1,
            await AuthData.AuditCountAsync(_db.Admin(), multi.Id, companyA, "success", target.Id.ToString("D"), AuthContract.RevokeSessionsAuditAction));
        Assert.Equal(0, await AuthData.AuditCountAsync(_db.Admin(), multi.Id, companyB, "success"));
    }

    [Fact(DisplayName = "AT-M1-06 a permission-protected endpoint without the company header is forbidden")]
    public async Task PermissionEndpointWithoutCompanyHeaderIsForbidden()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, manager));
        var target = await AuthData.UserAsync(_db.App(), (company, reader));
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), target.Id);
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(admin);

        using var response = await client.RevokeSessionsAsync(target.Id, company: null);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), target.Id));
    }

    [Theory(DisplayName = "AT-M1-06 a malformed company header is rejected with 400")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-00000000000Z")]
    [InlineData("' OR 1=1 --")]
    public async Task MalformedCompanyHeaderIsRejected(string header)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuthContract.Me, rawCompanyHeader: header);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.CompanyHeaderInvalid);
    }

    [Fact(DisplayName = "AT-M1-06 an unauthenticated request with a company header gets 401 and no audit row")]
    public async Task UnauthenticatedCompanyHeaderIs401()
    {
        var company = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = await client.MeAsync(company);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Unauthenticated);
        Assert.Equal(0, await AuthData.AuditCountAsync(_db.Admin(), null, company, "denied"));
    }

    [Fact(DisplayName = "AT-M1-06 revoke-sessions on a user outside the active company returns 404 like an unknown id")]
    public async Task RevokeSessionsOnForeignUserIsNotFound()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (companyA, manager));
        var foreignUser = await AuthData.UserAsync(_db.App(), (companyB, reader));
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), foreignUser.Id);
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(admin);

        using (var foreign = await client.RevokeSessionsAsync(foreignUser.Id, companyA))
        {
            using var problem = await Api.AssertProblemAsync(foreign, AuthContract.Problems.NotFound);
        }

        using (var unknown = await client.RevokeSessionsAsync(Guid.CreateVersion7(), companyA))
        {
            using var problem = await Api.AssertProblemAsync(unknown, AuthContract.Problems.NotFound);
        }

        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), foreignUser.Id));
    }

    [Fact(DisplayName = "AT-M1-02 revoke-sessions by a user without core.users.manage in the active company is forbidden")]
    public async Task RevokeSessionsWithoutPermissionIsForbidden()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var rep = await AuthData.RoleAsync(_db.App(), "crm.accounts.read", "crm.accounts.create");
        var salesRep = await AuthData.UserAsync(_db.App(), (company, rep));
        var colleague = await AuthData.UserAsync(_db.App(), (company, rep));
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), colleague.Id);
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(salesRep);

        using var response = await client.RevokeSessionsAsync(colleague.Id, company);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), colleague.Id));
    }
}
