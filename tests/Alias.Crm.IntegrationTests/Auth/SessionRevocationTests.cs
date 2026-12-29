using System.Net;
using Alias.Core.Identity;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-17: session revocation and permission revalidation (ADR-0005). The cookie obtained <i>before</i> the change is
/// replayed on the next request; nothing is trusted from the cookie.
/// </summary>
public sealed class SessionRevocationTests
{
    private readonly PostgresFixture _db;

    public SessionRevocationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-17 after a password change the existing cookie is rejected on its next request")]
    public async Task PasswordChangeRejectsExistingCookie()
    {
        var (_, user) = await ReaderAsync();
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);
        await AssertSignedInAsync(client);

        // T03 contract: password changes go through Identity's UserManager registered in the host (no M1 endpoint).
        var newPassword = Seed.SyntheticSeeder.GeneratePassword();
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AliasUser>>();
            var entity = await users.FindByIdAsync(user.Id.ToString("D"));
            Assert.NotNull(entity);
            var result = await users.ChangePasswordAsync(entity, user.Password, newPassword);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Code)));
        }

        await AssertRejectedAsync(client);

        // The new password works for a new session.
        using var fresh = host.NewClient();
        await fresh.LoginOkAsync(user with { Password = newPassword });
        await AssertSignedInAsync(fresh);
    }

    [Fact(DisplayName = "AT-M1-17 after the user is disabled the existing cookie is rejected on its next request")]
    public async Task DisabledUserRejectsExistingCookie()
    {
        var (_, user) = await ReaderAsync();
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);
        await AssertSignedInAsync(client);

        // Only the flag changes (no stamp update): the per-request validation must check is_disabled itself.
        await Sql.ExecAsync(_db.App(), "UPDATE core.users SET is_disabled = true WHERE id = @id", ("id", user.Id));

        await AssertRejectedAsync(client);
    }

    [Fact(DisplayName = "AT-M1-17 after all memberships are removed the existing cookie is rejected on its next request")]
    public async Task AllMembershipsRemovedRejectsExistingCookie()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);
        await AssertSignedInAsync(client);

        await AuthData.RemoveAllMembershipsAsync(_db.App(), user.Id);

        await AssertRejectedAsync(client);
    }

    [Fact(DisplayName = "AT-M1-17 after an admin revokes the sessions the existing cookie is rejected on its next request")]
    public async Task AdminRevokeRejectsExistingCookie()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var adminRole = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, adminRole));
        var victim = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var adminClient = host.NewClient();
        await adminClient.StartSessionAsync(admin);
        using var victimLaptop = host.NewClient();
        await victimLaptop.LoginOkAsync(victim);
        using var victimPhone = host.NewClient();
        await victimPhone.LoginOkAsync(victim);
        await AssertSignedInAsync(victimLaptop);

        using (var revoke = await adminClient.RevokeSessionsAsync(victim.Id, company))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        }

        await AssertRejectedAsync(victimLaptop);
        await AssertRejectedAsync(victimPhone);
        await AssertSignedInAsync(adminClient);
        Assert.Equal(
            1,
            await AuthData.AuditCountAsync(_db.Admin(), admin.Id, company, "success", victim.Id.ToString("D"), AuthContract.RevokeSessionsAuditAction));

        // Idempotent: repeating the revocation is accepted; the victim can sign in again afterwards.
        using (var again = await adminClient.RevokeSessionsAsync(victim.Id, company))
        {
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        }

        using var newSession = host.NewClient();
        await newSession.LoginOkAsync(victim);
        await AssertSignedInAsync(newSession);
    }

    [Fact(DisplayName = "AT-M1-17 after a role is removed the permission is denied on the next request without re-login")]
    public async Task RoleRemovedDeniesPermissionOnNextRequest()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var user = await AuthData.UserAsync(_db.App(), (company, reader), (company, manager));
        var target = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        using (var allowed = await client.RevokeSessionsAsync(target.Id, company))
        {
            Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        }

        await AuthData.RemoveRoleAsync(_db.App(), user.Id, company, manager);

        using (var denied = await client.RevokeSessionsAsync(target.Id, company))
        {
            using var problem = await Api.AssertProblemAsync(denied, AuthContract.Problems.Forbidden);
        }

        // Still signed in (same cookie, no re-login); /auth/me reflects the database, not the cookie.
        using var me = await client.MeAsync(company);
        using var json = await Api.AssertOkJsonAsync(me);
        Assert.Equal(["crm.accounts.read"], Api.PermissionsIn(json, company).ToList());
    }

    [Fact(DisplayName = "AT-M1-17 after a membership is removed in one company that company is denied on the next request")]
    public async Task MembershipRemovedInOneCompanyDeniesThatCompany()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);
        using (var before = await client.MeAsync(companyB))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        await AuthData.RemoveMembershipAsync(_db.App(), user.Id, companyB);

        using (var denied = await client.MeAsync(companyB))
        {
            using var problem = await Api.AssertProblemAsync(denied, AuthContract.Problems.CompanyDenied);
        }

        using var stillMemberOfA = await client.MeAsync(companyA);
        using var json = await Api.AssertOkJsonAsync(stillMemberOfA);
        Assert.Empty(Api.PermissionsIn(json, companyB));
    }

    private async Task<(Guid Company, TestUser User)> ReaderAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        return (company, await AuthData.UserAsync(_db.App(), (company, reader)));
    }

    private static async Task AssertSignedInAsync(ApiClient client)
    {
        using var me = await client.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    private static async Task AssertRejectedAsync(ApiClient client)
    {
        using var me = await client.MeAsync();
        using var problem = await Api.AssertProblemAsync(me, AuthContract.Problems.Unauthenticated);
    }
}
