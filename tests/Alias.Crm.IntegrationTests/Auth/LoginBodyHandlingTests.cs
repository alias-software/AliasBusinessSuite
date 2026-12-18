using System.Text;
using System.Text.Json;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Review round 2 (T03-1 / L1): login body read errors are answered with a pinned problem and never set a cookie — an
/// unknown charset on a JSON media type is 415 <c>unsupported-media-type</c>; a body over 8 KB is 400
/// <c>validation-failed</c>.
/// </summary>
public sealed class LoginBodyHandlingTests
{
    private readonly PostgresFixture _db;

    public LoginBodyHandlingTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 login with application/json and an unknown charset is rejected with 415 and sets no cookie")]
    public async Task UnknownCharsetIsUnsupportedMediaType()
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password })));
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=bogus");

            using var response = await http.PostAsync(new Uri(T03Contract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, T03Contract.Problems.UnsupportedMediaType);
        }
    }

    [Fact(DisplayName = "AT-M1-01 login with a body over 8 KB is rejected with 400 validation-failed and sets no cookie")]
    public async Task OversizedBodyIsRejected()
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

            // Valid credentials, padded past the limit with an extra property the binder would otherwise ignore.
            var json = JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password, padding = new string('a', 9 * 1024) });
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await http.PostAsync(new Uri(T03Contract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, T03Contract.Problems.LoginInvalid);
        }
    }

    private async Task<(CrmHost Host, TestUser User)> HostWithUserAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        return (new CrmHost(_db.App()), user);
    }
}
