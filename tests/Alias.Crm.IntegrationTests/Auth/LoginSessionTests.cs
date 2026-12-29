using System.Net;
using System.Text.Json;
using Alias.Core.AspNetCore.Security;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-01: login, session cookie, generic failures, lockout, logout (ADR-0005). Real host + real PostgreSQL 18.
/// </summary>
public sealed class LoginSessionTests
{
    private readonly PostgresFixture _db;

    public LoginSessionTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 valid synthetic user logs in and every session cookie is HttpOnly Secure SameSite=Strict")]
    public async Task ValidUserLogsInWithHardenedCookies()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var login = await client.LoginAsync(user.UserName, user.Password);

        Assert.True(login.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, $"login returned {(int)login.StatusCode}");
        var setCookies = ApiClient.SetCookieHeaders(login);
        Assert.NotEmpty(setCookies);
        Assert.All(setCookies, AssertHardened);

        // No token in the body (only the antiforgery endpoint returns a token), and never the password.
        var body = await login.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(user.Password, body, StringComparison.Ordinal);
        Assert.All(client.Cookies.Values, value => Assert.DoesNotContain(value, body, StringComparison.Ordinal));

        // The session works, and the antiforgery cookie is hardened too.
        using var me = await client.MeAsync();
        using var json = await Api.AssertOkJsonAsync(me);
        Assert.Equal(user.Id, json.RootElement.GetProperty("user").GetProperty("id").GetGuid());
        using var antiforgery = await client.SendAsync(HttpMethod.Get, AuthContract.Antiforgery);
        Assert.Equal(HttpStatusCode.OK, antiforgery.StatusCode);
        Assert.All(ApiClient.SetCookieHeaders(antiforgery), AssertHardened);
    }

    [Fact(DisplayName = "AT-M1-01 me returns the user, memberships and per-company permissions loaded from the database")]
    public async Task MeReturnsUserMembershipsAndPermissionsPerCompany()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var creator = await AuthData.RoleAsync(_db.App(), "crm.accounts.read", "crm.accounts.create");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, creator));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var me = await client.MeAsync();
        using var json = await Api.AssertOkJsonAsync(me);

        var userJson = json.RootElement.GetProperty("user");
        Assert.Equal(user.Id, userJson.GetProperty("id").GetGuid());
        Assert.Equal(user.UserName, userJson.GetProperty("userName").GetString());
        Assert.False(string.IsNullOrEmpty(userJson.GetProperty("displayName").GetString()));
        Assert.Equal(2, json.RootElement.GetProperty("memberships").GetArrayLength());
        Assert.Equal(["crm.accounts.read"], Api.PermissionsIn(json, companyA).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(
            ["crm.accounts.create", "crm.accounts.read"],
            Api.PermissionsIn(json, companyB).Order(StringComparer.Ordinal).ToList());
        Assert.DoesNotContain("passwordHash", json.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", json.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "AT-M1-01 unknown user, wrong password, locked out and disabled user all get the same generic 401")]
    public async Task LoginFailuresAreGeneric401()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var wrongPassword = await AuthData.UserAsync(_db.App(), (company, role));
        var locked = await AuthData.UserAsync(_db.App(), (company, role));
        var disabled = await AuthData.UserAsync(_db.App(), (company, role));
        await Sql.ExecAsync(
            _db.App(),
            "UPDATE core.users SET lockout_end = now() + interval '1 hour' WHERE id = @id",
            ("id", locked.Id));
        await Sql.ExecAsync(_db.App(), "UPDATE core.users SET is_disabled = true WHERE id = @id", ("id", disabled.Id));
        await using var host = new CrmHost(_db.App());

        var bodies = new List<string>();
        foreach (var (userName, password) in new[]
        {
            ("nobody." + Guid.CreateVersion7().ToString("N") + "@demo.alias.example", wrongPassword.Password),
            (wrongPassword.UserName, wrongPassword.Password + "x"),
            (locked.UserName, locked.Password),
            (disabled.UserName, disabled.Password),
        })
        {
            using var client = host.NewClient();
            using var response = await client.LoginAsync(userName, password);
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginFailed);
            Assert.DoesNotContain(userName, problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            bodies.Add(WithoutVolatileMembers(problem.RootElement));

            // No session was created.
            using var me = await client.MeAsync();
            Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        }

        Assert.Single(bodies.Distinct(StringComparer.Ordinal));
    }

    [Fact(DisplayName = "AT-M1-01 five failed logins lock the account for 15 minutes and the right password is then refused")]
    public async Task FiveFailuresLockOutForFifteenMinutes()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await client.LoginAsync(user.UserName, "Wrong-password-" + attempt);
            using var failure = await Api.AssertProblemAsync(failed, AuthContract.Problems.LoginFailed);
        }

        // Locked for 15 minutes (measured on the database clock, so the test does not depend on the host clock).
        var remainingSeconds = await Sql.ScalarAsync<double>(
            _db.App(),
            "SELECT extract(epoch FROM lockout_end - now())::float8 FROM core.users WHERE id = @id",
            ("id", user.Id));
        Assert.InRange(remainingSeconds, 14 * 60, 15 * 60 + 5);

        using var correct = await client.LoginAsync(user.UserName, user.Password);
        using var problem = await Api.AssertProblemAsync(correct, AuthContract.Problems.LoginFailed);
        using var me = await client.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact(DisplayName = "AT-M1-01 logout invalidates the session server side so a copied cookie is rejected")]
    public async Task LogoutInvalidatesSessionServerSide()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var browser = host.NewClient();
        await browser.StartSessionAsync(user);
        using var stolenCopy = host.NewClient();
        stolenCopy.ImportSession(browser);
        var stampBefore = await AuthData.SecurityStampAsync(_db.App(), user.Id);

        using var logout = await browser.LogoutAsync();

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.NotEqual(stampBefore, await AuthData.SecurityStampAsync(_db.App(), user.Id));
        using var replay = await stolenCopy.MeAsync();
        using var problem = await Api.AssertProblemAsync(replay, AuthContract.Problems.Unauthenticated);
    }

    [Fact(DisplayName = "AT-M1-01 session cookie scheme is configured sliding 8 h with HttpOnly Secure SameSite=Strict")]
    public async Task CookieSchemeOptions()
    {
        await using var host = new CrmHost(_db.App());
        var schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();
        var scheme = await schemes.GetDefaultAuthenticateSchemeAsync();
        Assert.NotNull(scheme);
        var options = host.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(scheme.Name);

        Assert.Equal(TimeSpan.FromHours(8), options.ExpireTimeSpan);
        Assert.True(options.SlidingExpiration);
        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, options.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Strict, options.Cookie.SameSite);
    }

    [Fact(DisplayName = "AT-M1-01 session expires after 8 h without activity (sliding)")]
    public async Task SessionExpiresAfterEightIdleHours()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var user = await ReaderAsync();
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<TimeProvider>(clock));
        using var idle = host.NewClient();
        using var control = host.NewClient();
        await idle.LoginOkAsync(user);
        await control.LoginOkAsync(user);

        // Control: a session is still valid shortly before 8 h (so the limit is not shorter than 8 h).
        clock.Advance(TimeSpan.FromHours(7) + TimeSpan.FromMinutes(59));
        using (var stillValid = await control.MeAsync())
        {
            Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);
        }

        // The session without any activity is rejected just after 8 h (well before the 12 h absolute limit).
        clock.Advance(TimeSpan.FromMinutes(2));
        using var expired = await idle.MeAsync();
        using var problem = await Api.AssertProblemAsync(expired, AuthContract.Problems.Unauthenticated);
    }

    [Fact(DisplayName = "AT-M1-01 an active session is renewed (sliding) but ends 12 h after login (absolute): valid at 11 h 59, rejected at 12 h 01")]
    public async Task ActiveSessionEndsTwelveHoursAfterLogin()
    {
        Assert.Equal(TimeSpan.FromHours(12), AliasSession.AbsoluteLifetime);
        Assert.Equal(TimeSpan.FromHours(8), AliasSession.IdleTimeout);
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var user = await ReaderAsync();
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<TimeProvider>(clock));
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        // Activity every 5 h renews the cookie (more than half of 8 h elapsed): still valid at 10 h, past the first 8 h.
        foreach (var hours in new[] { 5, 5 })
        {
            clock.Advance(TimeSpan.FromHours(hours));
            using var active = await client.MeAsync();
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        }

        // Control: still valid at 11 h 59 (the absolute limit is not shorter than 12 h). The cookie renewed at 10 h is
        // valid until 18 h, so the rejection two minutes later can only come from the absolute lifetime.
        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromMinutes(59));
        using (var beforeLimit = await client.MeAsync())
        {
            Assert.Equal(HttpStatusCode.OK, beforeLimit.StatusCode);
        }

        clock.Advance(TimeSpan.FromMinutes(2));
        using var expired = await client.MeAsync();
        using var problem = await Api.AssertProblemAsync(expired, AuthContract.Problems.Unauthenticated);
    }

    private async Task<TestUser> ReaderAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        return await AuthData.UserAsync(_db.App(), (company, role));
    }

    private static void AssertHardened(string setCookie)
    {
        var attributes = setCookie.Split(';').Skip(1).Select(a => a.Trim()).ToList();
        Assert.Contains(attributes, a => a.Equals("httponly", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(attributes, a => a.Equals("secure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(attributes, a => a.Equals("samesite=strict", StringComparison.OrdinalIgnoreCase));
    }

    private static string WithoutVolatileMembers(JsonElement problem) =>
        string.Join(
            "|",
            problem.EnumerateObject()
                .Where(p => p.Name is not ("traceId" or "correlationId" or "instance"))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => p.Name + "=" + p.Value.GetRawText()));
}
