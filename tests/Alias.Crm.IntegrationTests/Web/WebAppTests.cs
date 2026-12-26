using System.Net;
using Alias.Core.AspNetCore.Web;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Web;

/// <summary>T09a: which files and routes the host serves without a session, and what stays denied.</summary>
public sealed class WebAppTests
{
    private static readonly string[] AnyMethod = { "ANY" };

    private readonly PostgresFixture _db;

    public WebAppTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-02 the anonymous endpoints of the whole host are exactly the listed ones")]
    public async Task AnonymousEndpointsAreExactlyTheListedOnes()
    {
        await using var host = new CrmHost(_db.App());

        var anonymous = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(static e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? AnyMethod)
                .Select(method => $"{method} /{e.RoutePattern.RawText?.TrimStart('/')}"))
            .Order(StringComparer.Ordinal);

        Assert.Equal(T09aContract.AnonymousEndpoints, anonymous);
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
        Assert.Equal(T09aContract.PageCsp, Header(response, "Content-Security-Policy"));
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
        Assert.Equal(T03Contract.ProblemJson, response.Content.Headers.ContentType?.MediaType);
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
        Assert.Equal(T03Contract.ProblemJson, denied.Content.Headers.ContentType?.MediaType);
        Assert.Equal(T03Contract.ProblemJson, forbidden.Content.Headers.ContentType?.MediaType);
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

    [Theory(DisplayName = "T09a the host refuses to start with a web build path that is not a complete build, and names the setting")]
    [InlineData("missing-folder", null, "does not exist")]
    [InlineData(null, "index.html", "index.html")]
    [InlineData(null, "assets/" + WebBuild.Script, WebBuild.Script)]
    public void IncompleteBuildRefusesTheStart(string? folder, string? deleted, string reason)
    {
        using var build = new WebBuild();
        if (deleted is not null)
        {
            build.Delete(deleted);
        }

        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(null);
        builder.Configuration[T09aContract.PathKey] = folder is null ? build.Path : Path.Combine(build.Path, folder);
        builder.Services.AddAliasWebApp();
        using var host = builder.Build();

        // The check the host runs before it starts. Not through CrmHost: its factory may report a refused start as
        // ObjectDisposedException when the entry point has already ended.
        var validator = host.Services.GetRequiredService<IStartupValidator>();
        var exception = Assert.Throws<OptionsValidationException>(validator.Validate);

        Assert.Contains(T09aContract.PathKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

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
