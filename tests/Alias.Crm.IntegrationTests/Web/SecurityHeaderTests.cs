using System.Net;
using System.Text;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Web;

/// <summary>T09a: the security headers of every response, whatever produced it.</summary>
public sealed class SecurityHeaderTests
{
    private readonly PostgresFixture _db;

    public SecurityHeaderTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "T09a every response carries the security headers and nothing but hashed assets is stored")]
    [InlineData("GET", "/", 200)]
    [InlineData("GET", "/accounts", 200)]
    [InlineData("GET", "/favicon.svg", 200)]
    [InlineData("GET", "/assets/" + WebBuild.Script, 200)]
    [InlineData("GET", "/assets/missing.js", 404)]
    [InlineData("GET", "/health/live", 200)]
    [InlineData("GET", "/.env", 401)]
    [InlineData("GET", "/api/v1/auth/me", 401)]
    [InlineData("GET", "/api/v1/unknown", 401)]
    [InlineData("POST", "/api/v1/auth/login", 415)]
    public async Task EveryResponseHasTheHeaders(string method, string path, int status)
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();

        using var response = await client.SendContentAsync(
            new HttpMethod(method), path, method == "POST" ? new StringContent("x", Encoding.UTF8, "text/plain") : null);

        Assert.Equal(status, (int)response.StatusCode);
        AssertHeaders(response, page: path is "/" or "/accounts");
        if (path != "/assets/" + WebBuild.Script)
        {
            Assert.Contains(path == "/favicon.svg" ? "no-cache" : "no-store", Values(response, "Cache-Control"), StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "T09a API answers with a session and unexpected errors carry the security headers")]
    public async Task SignedInAnswersAndErrorsHaveTheHeaders()
    {
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<IAntiforgery, BrokenAntiforgery>());
        using var client = host.NewClient();
        var company = await TestData.CompanyAsync(_db.App());
        await client.LoginOkAsync(await AuthData.UserAsync(_db.App(), (company, await AuthData.RoleAsync(_db.App(), "crm.accounts.read"))));

        using var me = await client.MeAsync();
        using var error = await client.SendAsync(HttpMethod.Get, AuthContract.Antiforgery);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        foreach (var response in new[] { me, error })
        {
            AssertHeaders(response, page: false);
            Assert.Equal("no-store", Values(response, "Cache-Control"));
        }
    }

    [Fact(DisplayName = "T09a 304, 412 and 429 answers carry the security headers, and only the 304 keeps its caching headers")]
    public async Task ConditionalAndLimitedAnswersHaveTheHeaders()
    {
        const string Asset = "/assets/" + WebBuild.Script;
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();
        using var first = await client.SendAsync(HttpMethod.Get, Asset);

        using var notModified = await client.SendAsync(HttpMethod.Get, Asset, headers: Condition("If-None-Match", Values(first, "ETag")));
        using var failed = await client.SendAsync(HttpMethod.Get, Asset, headers: Condition("If-Match", "\"x\""));
        var limited = await client.SendAsync(HttpMethod.Post, AuthContract.Login, new { });
        for (var attempt = 1; attempt <= 30 && limited.StatusCode != HttpStatusCode.TooManyRequests; attempt++)
        {
            limited.Dispose();
            limited = await client.SendAsync(HttpMethod.Post, AuthContract.Login, new { });
        }

        using (limited)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            AssertHeaders(limited, page: false);
            Assert.Equal("no-store", Values(limited, "Cache-Control"));
        }

        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        AssertHeaders(notModified, page: false);
        Assert.Contains("immutable", Values(notModified, "Cache-Control"), StringComparison.Ordinal);
        Assert.Equal(Values(first, "ETag"), Values(notModified, "ETag"));

        Assert.Equal(HttpStatusCode.PreconditionFailed, failed.StatusCode);
        AssertHeaders(failed, page: false);
        Assert.Equal("no-store", Values(failed, "Cache-Control"));
    }

    [Theory(DisplayName = "T09a over Kestrel no server banner is sent and a refused host name still gets the headers, without HTML")]
    [InlineData("localhost", 200)]
    [InlineData("attacker.example", 400)]
    public async Task KestrelSendsNoBanner(string hostName, int status)
    {
        await using var kestrel = LoopbackKestrel.Start(_db.App());

        using var response = await kestrel.ExchangeAsync(
            Encoding.ASCII.GetBytes($"GET /health/live HTTP/1.1\r\nHost: {hostName}\r\nConnection: close\r\n\r\n"));

        Assert.Equal(status, (int)response.StatusCode);
        AssertHeaders(response, page: false);
        Assert.DoesNotContain("<", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Condition(string name, string value) => new(StringComparer.Ordinal) { { name, value } };

    private static void AssertHeaders(HttpResponseMessage response, bool page)
    {
        Assert.Equal(page ? WebContract.PageCsp : WebContract.DefaultCsp, Values(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Values(response, "X-Content-Type-Options"));
        Assert.Equal("no-referrer", Values(response, "Referrer-Policy"));
        Assert.Equal("same-origin", Values(response, "Cross-Origin-Opener-Policy"));
        Assert.Equal("same-origin", Values(response, "Cross-Origin-Resource-Policy"));
        Assert.Equal(string.Empty, Values(response, "Server"));
        Assert.Equal(string.Empty, Values(response, "X-Powered-By"));
    }

    private static string Values(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : string.Empty;

    private sealed class BrokenAntiforgery : IAntiforgery
    {
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => throw new NotSupportedException("synthetic failure");

        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => throw new NotSupportedException("synthetic failure");

        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(true);

        public Task ValidateRequestAsync(HttpContext httpContext) => Task.CompletedTask;

        public void SetCookieTokenAndHeader(HttpContext httpContext) => throw new NotSupportedException("synthetic failure");
    }
}
