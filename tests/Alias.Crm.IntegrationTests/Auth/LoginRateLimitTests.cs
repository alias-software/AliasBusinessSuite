using System.Net;
using Alias.Core.AspNetCore.Security;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-01 (rate limits, ADR-0005): login is limited per client IP and per account name. Unknown account names are used
/// so lockout plays no part, and the per-account limit is shown to apply whether or not the account exists.
/// </summary>
public sealed class LoginRateLimitTests
{
    private readonly PostgresFixture _db;

    public LoginRateLimitTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 login is rate-limited per client IP with 429 problem details and Retry-After")]
    public async Task LoginIsRateLimitedPerIp()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        for (var attempt = 0; attempt < LoginRateLimiting.PerIpLimit; attempt++)
        {
            using var allowed = await client.LoginAsync(UnknownName(), "Not-the-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var limited = await client.LoginAsync(UnknownName(), "Not-the-password-1");
        using var problem = await Api.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests);
        Assert.True(limited.Headers.RetryAfter is not null, "429 without Retry-After");

        // Another client IP is not affected.
        using var other = host.NewClient();
        using var otherIp = await other.LoginAsync(UnknownName(), "Not-the-password-1");
        Assert.Equal(HttpStatusCode.Unauthorized, otherIp.StatusCode);
    }

    [Fact(DisplayName = "AT-M1-01 login is rate-limited per account name across client IPs")]
    public async Task LoginIsRateLimitedPerAccount()
    {
        await using var host = new CrmHost(_db.App());
        var account = UnknownName();

        for (var attempt = 0; attempt < LoginRateLimiting.PerAccountLimit; attempt++)
        {
            using var client = host.NewClient();
            using var allowed = await client.LoginAsync(account, "Not-the-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using (var fresh = host.NewClient())
        {
            // Same account, new IP, different letter case (the key is the normalised name).
            using var limited = await fresh.LoginAsync(account.ToUpperInvariant(), "Not-the-password-1");
            using var problem = await Api.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests);
            Assert.True(limited.Headers.RetryAfter is not null, "429 without Retry-After");
        }

        // Another account from a new IP is not affected.
        using var other = host.NewClient();
        using var otherAccount = await other.LoginAsync(UnknownName(), "Not-the-password-1");
        Assert.Equal(HttpStatusCode.Unauthorized, otherAccount.StatusCode);
    }

    private static string UnknownName() => "nobody." + Guid.CreateVersion7().ToString("N") + "@demo.alias.example";
}
