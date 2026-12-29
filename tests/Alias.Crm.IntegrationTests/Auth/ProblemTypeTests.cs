using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Security;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Review round 1: every T03 error carries a stable problem <c>type</c> <c>/problems/&lt;slug&gt;</c> (slugs of
/// <c>web/packages/api-client</c> <c>problemTypes</c>) with <c>messageKey</c> and <c>traceId</c> (M-02); API responses are not
/// cacheable (S-04); login accepts only JSON, so a cross-site form or text/plain post cannot sign anyone in (S-09).
/// </summary>
public sealed class ProblemTypeTests
{
    private readonly PostgresFixture _db;

    public ProblemTypeTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 T03 errors carry the pinned problem types and message keys with a trace id")]
    public async Task T03ErrorsCarryStableProblemTypes()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var other = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        var admin = await AuthData.UserAsync(_db.App(), (company, manager));
        await using var host = new CrmHost(_db.App());

        using (var anonymous = host.NewClient())
        {
            await AssertTypeAsync(await anonymous.LoginAsync(user.UserName, user.Password + "x"), AuthContract.Problems.LoginFailed);
            await AssertTypeAsync(await anonymous.LoginAsync(string.Empty, string.Empty), AuthContract.Problems.LoginInvalid);
            await AssertTypeAsync(await anonymous.MeAsync(), AuthContract.Problems.Unauthenticated);
        }

        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        await AssertTypeAsync(await client.MeAsync(other), AuthContract.Problems.CompanyDenied);
        await AssertTypeAsync(
            await client.SendAsync(HttpMethod.Get, AuthContract.Me, rawCompanyHeader: "not-a-guid"), AuthContract.Problems.CompanyHeaderInvalid);
        await AssertTypeAsync(await client.RevokeSessionsAsync(admin.Id, company), AuthContract.Problems.Forbidden);

        using var adminClient = host.NewClient();
        await adminClient.StartSessionAsync(admin);
        await AssertTypeAsync(
            await adminClient.SendAsync(HttpMethod.Post, AuthContract.RevokeSessions(user.Id), company: company, antiforgery: false),
            AuthContract.Problems.AntiforgeryInvalid);
        await AssertTypeAsync(await adminClient.RevokeSessionsAsync(Guid.CreateVersion7(), company), AuthContract.Problems.NotFound);

        var account = "nobody." + Guid.CreateVersion7().ToString("N") + "@demo.alias.example";
        for (var attempt = 0; attempt < LoginRateLimiting.PerAccountLimit; attempt++)
        {
            using var probe = host.NewClient();
            using var allowed = await probe.LoginAsync(account, "Not-the-password-1");
        }

        using var limitedClient = host.NewClient();
        await AssertTypeAsync(await limitedClient.LoginAsync(account, "Not-the-password-1"), AuthContract.Problems.RateLimited);
    }

    [Fact(DisplayName = "AT-M1-01 api responses are not cacheable (Cache-Control no-store)")]
    public async Task ApiResponsesAreNotCacheable()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using (var unauthenticated = await client.MeAsync())
        {
            Assert.True(unauthenticated.Headers.CacheControl?.NoStore, "401 problem is cacheable");
        }

        await client.LoginOkAsync(user);
        using var me = await client.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True(me.Headers.CacheControl?.NoStore, "/auth/me is cacheable");
    }

    [Theory(DisplayName = "AT-M1-01 login with a form or text/plain body is rejected with 415 unsupported-media-type and sets no cookie")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("text/plain")]
    [InlineData("multipart/form-data")]
    public async Task NonJsonLoginIsRejected(string mediaType)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        var json = JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password });
        var body = mediaType == "application/x-www-form-urlencoded"
            ? $"userName={Uri.EscapeDataString(user.UserName)}&password={Uri.EscapeDataString(user.Password)}"
            : json;
        using var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);

        using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Empty(ApiClient.SetCookieHeaders(response));
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.UnsupportedMediaType);
    }

    public static TheoryData<int> FrameworkStatuses() => new(AuthContract.Problems.Framework.Select(p => p.Status));

    [Theory(DisplayName = "AT-M1-01 framework problems (status-code pages, exception handler) get the pinned slug and message key")]
    [MemberData(nameof(FrameworkStatuses))]
    public async Task FrameworkProblemsGetPinnedTypeAndMessageKey(int status)
    {
        var expected = AuthContract.Problems.Framework.Single(p => p.Status == status);
        await using var host = new CrmHost(_db.App());
        var options = host.Services.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value;
        Assert.NotNull(options.CustomizeProblemDetails);
        await using var scope = host.Services.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Response.StatusCode = status;

        // As the framework creates it: default RFC 9110 type, no message key.
        var problem = new ProblemDetails { Status = status, Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1" };
        options.CustomizeProblemDetails(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });

        Assert.Equal(expected.Type, problem.Type);
        Assert.Equal(expected.MessageKey, Assert.IsType<string>(problem.Extensions["messageKey"]));
    }

    private static async Task AssertTypeAsync(HttpResponseMessage response, AuthContract.ProblemType expected)
    {
        using (response)
        {
            using var problem = await Api.AssertProblemAsync(response, expected);
        }
    }
}
