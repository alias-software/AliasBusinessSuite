using System.Net;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-09: a state-changing request without a valid antiforgery token is rejected with no state change and no
/// success audit. The state-changing T03 endpoints are revoke-sessions (changes the target's security stamp, audited)
/// and logout (ends the caller's session).
/// </summary>
public sealed class AntiforgeryTests
{
    private readonly PostgresFixture _db;

    public AntiforgeryTests(PostgresFixture db)
    {
        _db = db;
    }

    public enum TokenCase
    {
        Missing,
        Garbage,
        OtherUsersToken,
        TokenWithoutAntiforgeryCookie,
    }

    [Theory(DisplayName = "AT-M1-09 revoke-sessions without a valid antiforgery token is rejected with no state change and no audit")]
    [InlineData(TokenCase.Missing)]
    [InlineData(TokenCase.Garbage)]
    [InlineData(TokenCase.OtherUsersToken)]
    [InlineData(TokenCase.TokenWithoutAntiforgeryCookie)]
    public async Task RevokeSessionsWithoutValidTokenIsRejected(TokenCase tokenCase)
    {
        var (company, admin, target) = await AdminAndTargetAsync();
        await using var host = new CrmHost(_db.App());
        using var adminClient = host.NewClient();
        await adminClient.StartSessionAsync(admin);
        using var targetClient = host.NewClient();
        await targetClient.StartSessionAsync(target);
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), target.Id);

        HttpResponseMessage response;
        switch (tokenCase)
        {
            case TokenCase.Missing:
                response = await adminClient.SendAsync(HttpMethod.Post, AuthContract.RevokeSessions(target.Id), company: company, antiforgery: false);
                break;
            case TokenCase.Garbage:
                response = await adminClient.SendAsync(
                    HttpMethod.Post, AuthContract.RevokeSessions(target.Id), company: company, antiforgeryToken: "CfDJ8-forged-token");
                break;
            case TokenCase.OtherUsersToken:
                response = await adminClient.SendAsync(
                    HttpMethod.Post, AuthContract.RevokeSessions(target.Id), company: company, antiforgeryToken: targetClient.AntiforgeryToken);
                break;
            default:
                // Valid request token, but the antiforgery cookie it pairs with is not sent (session cookie only).
                using (var cookieless = host.NewClient())
                {
                    cookieless.ImportSession(adminClient);
                    cookieless.KeepOnlyLoginCookies();
                    Assert.True(cookieless.Cookies.Count > 0, "the session cookie must remain");
                    Assert.True(cookieless.Cookies.Count < adminClient.Cookies.Count, "the antiforgery cookie must be dropped");
                    response = await cookieless.SendAsync(HttpMethod.Post, AuthContract.RevokeSessions(target.Id), company: company);
                }

                break;
        }

        using (response)
        {
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.AntiforgeryInvalid);
        }

        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), target.Id));
        using (var targetStillSignedIn = await targetClient.MeAsync())
        {
            Assert.Equal(HttpStatusCode.OK, targetStillSignedIn.StatusCode);
        }

        Assert.Equal(0, await AuthData.AuditCountAsync(_db.Admin(), admin.Id, null, "success", target.Id.ToString("D")));

        // Control: the same request with the caller's own valid token succeeds.
        using var valid = await adminClient.RevokeSessionsAsync(target.Id, company);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
    }

    [Theory(DisplayName = "AT-M1-09 logout without a valid antiforgery token is rejected with no logout audit and the session stays valid")]
    [InlineData(TokenCase.Missing)]
    [InlineData(TokenCase.Garbage)]
    [InlineData(TokenCase.OtherUsersToken)]
    [InlineData(TokenCase.TokenWithoutAntiforgeryCookie)]
    public async Task LogoutWithoutValidTokenIsRejected(TokenCase tokenCase)
    {
        var (_, other, user) = await AdminAndTargetAsync();
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        using var otherClient = host.NewClient();
        await otherClient.StartSessionAsync(other);
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), user.Id);

        HttpResponseMessage response;
        switch (tokenCase)
        {
            case TokenCase.Missing:
                response = await client.SendAsync(HttpMethod.Post, AuthContract.Logout, antiforgery: false);
                break;
            case TokenCase.Garbage:
                response = await client.SendAsync(HttpMethod.Post, AuthContract.Logout, antiforgeryToken: "CfDJ8-forged-token");
                break;
            case TokenCase.OtherUsersToken:
                response = await client.SendAsync(HttpMethod.Post, AuthContract.Logout, antiforgeryToken: otherClient.AntiforgeryToken);
                break;
            default:
                // Valid request token of this session, but the antiforgery cookie it pairs with is not sent.
                using (var cookieless = host.NewClient())
                {
                    cookieless.ImportSession(client);
                    cookieless.KeepOnlyLoginCookies();
                    Assert.True(cookieless.Cookies.Count > 0, "the session cookie must remain");
                    Assert.True(cookieless.Cookies.Count < client.Cookies.Count, "the antiforgery cookie must be dropped");
                    response = await cookieless.SendAsync(HttpMethod.Post, AuthContract.Logout);
                }

                break;
        }

        using (response)
        {
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.AntiforgeryInvalid);
        }

        Assert.Equal(stampBefore, await AuthData.SecurityStampAsync(_db.App(), user.Id));
        Assert.Equal(0, await LogoutAuditCountAsync(user.Id));
        using (var me = await client.MeAsync())
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        // Control: the same logout with the caller's own valid token succeeds, changes the stamp and is audited once
        // (so the zero above is not vacuous).
        using (var valid = await client.LogoutAsync())
        {
            Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        }

        Assert.NotEqual(stampBefore, await AuthData.SecurityStampAsync(_db.App(), user.Id));
        Assert.Equal(1, await LogoutAuditCountAsync(user.Id));
    }

    [Fact(DisplayName = "AT-M1-09 the antiforgery token is only issued to an authenticated session")]
    public async Task AntiforgeryTokenRequiresSession()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, AuthContract.Antiforgery);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Unauthenticated);
    }

    /// <summary>Logout audit rows of the user, any outcome.</summary>
    private async Task<long> LogoutAuditCountAsync(Guid userId) =>
        await Sql.ScalarAsync<long>(
            _db.Admin(),
            "SELECT count(*) FROM core.audit_events WHERE action = @action AND (actor_id = @user OR lower(object_id) = lower(@user::text))",
            ("action", AuthContract.LogoutAuditAction),
            ("user", userId));

    private async Task<(Guid Company, TestUser Admin, TestUser Target)> AdminAndTargetAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var adminRole = await AuthData.RoleAsync(_db.App(), "core.users.manage", "crm.accounts.read");
        var readerRole = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, adminRole));
        var target = await AuthData.UserAsync(_db.App(), (company, readerRole));
        return (company, admin, target);
    }
}
