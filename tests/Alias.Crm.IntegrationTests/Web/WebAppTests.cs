using System.Net;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Web;

/// <summary>T09a: which files and routes the host serves without a session, and what stays denied.</summary>
public sealed class WebAppTests
{
    private static readonly string[] AnyMethod = { "ANY" };

    private static readonly string[] ProbeAnonymous = { "GET /probe/anonymous", "GET /probe/short-circuit" };

    private readonly PostgresFixture _db;

    public WebAppTests(PostgresFixture db)
    {
        _db = db;
    }

    /// <summary>
    /// Covers endpoints only. Content written by middleware (the entry page on client routes) has no endpoint; the behaviour
    /// tests below cover it.
    /// </summary>
    [Fact(DisplayName = "AT-M1-02 the anonymous endpoints of the whole host are exactly the listed ones")]
    public async Task AnonymousEndpointsAreExactlyTheListedOnes()
    {
        await using var host = new CrmHost(_db.App());

        var anonymous = AnonymousEndpoints(host.Services.GetRequiredService<EndpointDataSource>().Endpoints);

        Assert.Equal(WebContract.AnonymousEndpoints, anonymous);
    }

    [Fact(DisplayName = "AT-M1-02 the anonymous endpoint check reports a short-circuited endpoint without authorization metadata")]
    public async Task AnonymousEndpointCheckReportsBareShortCircuit()
    {
        // Self-test on synthetic endpoints: a short circuit skips the authorization middleware, and so the fallback policy.
        await using var app = WebApplication.CreateSlimBuilder().Build();
        app.MapGet("/probe/short-circuit", static () => "public").ShortCircuit();
        app.MapGet("/probe/anonymous", static () => "public").AllowAnonymous();
        app.MapGet("/probe/policy", static () => "denied").RequireAuthorization("crm.accounts.read");

        var anonymous = AnonymousEndpoints(((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints));

        Assert.Equal(ProbeAnonymous, anonymous);
    }

    [Theory(DisplayName = "T09a the entry page answers / and every client route, without a session and never cached")]
    [InlineData("/")]
    [InlineData("/accounts")]
    [InlineData("/accounts/")]
    [InlineData("/accounts/new")]
    [InlineData("/accounts/019ad000-0000-7000-8000-000000000001?search=x")]
    [InlineData("/unknown-page")]
    [InlineData("/apiary")]
    public async Task ClientRoutesAnswerTheEntryPage(string path)
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, path);
        using var head = await client.SendAsync(HttpMethod.Head, path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Contains(WebBuild.EntryMarker, await BodyAsync(response), StringComparison.Ordinal);
        Assert.Equal("no-store", Header(response, "Cache-Control"));
        Assert.Equal(WebContract.PageCsp, Header(response, "Content-Security-Policy"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await BodyAsync(head));
    }

    [Theory(DisplayName = "T09a hashed assets are immutable, other static files are revalidated")]
    [InlineData("/assets/index-AbCd_123.js", "text/javascript; charset=utf-8", "public, max-age=31536000, immutable")]
    [InlineData("/assets/index-AbCd_123.css", "text/css; charset=utf-8", "public, max-age=31536000, immutable")]
    [InlineData("/assets/Font-AbCd_123.woff2", "font/woff2", "public, max-age=31536000, immutable")]
    [InlineData("/assets/plain.js", "text/javascript; charset=utf-8", "no-cache")]
    [InlineData("/favicon.svg", "image/svg+xml", "no-cache")]
    public async Task StaticFilesHaveTheirTypeAndCachePolicy(string path, string contentType, string cacheControl)
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.ToString());
        Assert.Equal(CacheParts(cacheControl), CacheParts(Header(response, "Cache-Control")));
        var tag = Header(response, "ETag");
        Assert.NotNull(tag);

        using var again = await client.SendAsync(
            HttpMethod.Get, path, headers: new Dictionary<string, string>(StringComparer.Ordinal) { { "If-None-Match", tag } });
        Assert.Equal(HttpStatusCode.NotModified, again.StatusCode);
    }

    [Theory(DisplayName = "T09a source maps, dot files, unlisted files, listings and traversal are never served")]
    [InlineData("/assets/index-AbCd_123.js.map")]
    [InlineData("/assets/.hidden.js")]
    [InlineData("/assets/notes.txt")]
    [InlineData("/assets/nested/inner-AbCd_123.js")]
    [InlineData("/assets/missing-AbCd_123.js")]
    [InlineData("/assets")]
    [InlineData("/assets/")]
    [InlineData("/assets/..%2F.env")]
    [InlineData("/assets/..%2F..%2Foutside.js")]
    [InlineData("/assets/..%5C..%5Coutside.js")]
    [InlineData("/assets/%2e%2e/.env")]
    [InlineData("/.env")]
    [InlineData("/%2eenv")]
    [InlineData("/.git/config")]
    [InlineData("/index.html")]
    [InlineData("/other.html")]
    [InlineData("/appsettings.json")]
    public async Task OtherFilesAreNeverServed(string path)
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, path);

        var body = await BodyAsync(response);
        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized, $"{(int)response.StatusCode}: {body}");
        Assert.Equal(AuthContract.ProblemJson, response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("secret-marker", body, StringComparison.Ordinal);
        Assert.Equal("no-store", Header(response, "Cache-Control"));
    }

    [Theory(DisplayName = "AT-M1-02 an unknown API path is denied and never answers HTML, signed in or not")]
    [InlineData("GET", "/api")]
    [InlineData("GET", "/api/")]
    [InlineData("GET", "/api/v1")]
    [InlineData("GET", "/api/v1/unknown")]
    [InlineData("GET", "/API/V1/unknown")]
    [InlineData("GET", "/api/v2/crm/accounts")]
    [InlineData("GET", "/api%2Fv1%2Funknown")]
    [InlineData("GET", "//api/v1/unknown")]
    [InlineData("GET", "/api/v1/auth/login")]
    [InlineData("GET", "/api/v1/crm/accounts/not-a-guid")]
    [InlineData("HEAD", "/api/v1/unknown")]
    [InlineData("POST", "/api/v1/unknown")]
    [InlineData("GET", "/health")]
    [InlineData("GET", "/health/ready")]
    [InlineData("POST", "/")]
    [InlineData("POST", "/accounts")]
    public async Task UnknownApiPathsAreDeniedWithoutHtml(string method, string path)
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var anonymous = host.NewClient();
        using var signedIn = host.NewClient();
        await signedIn.StartSessionAsync(await UserAsync());

        using var denied = await anonymous.SendAsync(new HttpMethod(method), Absolute(path));
        using var forbidden = await signedIn.SendAsync(new HttpMethod(method), Absolute(path));

        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(AuthContract.ProblemJson, denied.Content.Headers.ContentType?.MediaType);
        Assert.Equal(AuthContract.ProblemJson, forbidden.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(WebBuild.EntryMarker, await BodyAsync(denied) + await BodyAsync(forbidden), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "T09a without a web build the API works and the page paths answer a clear 404")]
    public async Task HostWorksWithoutAWebBuild()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(await UserAsync());

        using var me = await client.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        foreach (var path in new[] { "/", "/accounts" })
        {
            using var page = await client.SendAsync(HttpMethod.Get, path);
            using var problem = await Api.AssertProblemAsync(page, HttpStatusCode.NotFound);
            Assert.Equal("The web application is not installed on this server.", problem.RootElement.GetProperty("title").GetString());
            Assert.Equal("/problems/not-found", problem.RootElement.GetProperty("type").GetString());
        }

        foreach (var path in new[] { "/favicon.svg", "/assets/index-AbCd_123.js" })
        {
            using var file = await client.SendAsync(HttpMethod.Get, path);
            using var problem = await Api.AssertProblemAsync(file, HttpStatusCode.NotFound);
        }
    }

    [Fact(DisplayName = "T09a pages and static files are served without reading the session or the database")]
    public async Task StaticFilesIgnoreTheSession()
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();
        var user = await UserAsync();
        await client.StartSessionAsync(user);
        await AuthData.RemoveAllMembershipsAsync(_db.App(), user.Id);

        // A revalidated session would be rejected here, and its cookie deleted.
        foreach (var path in new[] { "/", "/accounts", "/favicon.svg", "/assets/" + WebBuild.Script })
        {
            using var response = await client.SendAsync(HttpMethod.Get, path, company: Guid.CreateVersion7());
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty(ApiClient.SetCookieHeaders(response));
        }

        using var me = await client.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.NotEmpty(ApiClient.SetCookieHeaders(me));
    }

    /// <summary>
    /// "METHOD /route" of every endpoint marked anonymous, or without any authorization metadata: the fallback policy denies the
    /// latter, but not when the endpoint is short-circuited.
    /// </summary>
    private static List<string> AnonymousEndpoints(IEnumerable<Endpoint> endpoints) =>
        endpoints.OfType<RouteEndpoint>()
            .Where(static e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || (e.Metadata.GetMetadata<IAuthorizeData>() is null && e.Metadata.GetMetadata<AuthorizationPolicy>() is null))
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? AnyMethod)
                .Select(method => $"{method} /{e.RoutePattern.RawText?.TrimStart('/')}"))
            .Order(StringComparer.Ordinal)
            .ToList();

    private async Task<TestUser> UserAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        return await AuthData.UserAsync(_db.App(), (company, await AuthData.RoleAsync(_db.App(), "crm.accounts.read")));
    }

    /// <summary>A path that starts with two slashes would be read as another host.</summary>
    private static string Absolute(string path) => path.StartsWith("//", StringComparison.Ordinal) ? "/." + path : path;

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;

    private static IEnumerable<string> CacheParts(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal);

    private static Task<string> BodyAsync(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
}
