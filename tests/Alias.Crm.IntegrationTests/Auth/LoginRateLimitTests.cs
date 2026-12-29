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
        Assert.Equal(20, LoginRateLimiting.PerIpLimit);
        Assert.Equal(TimeSpan.FromMinutes(1), LoginRateLimiting.PerIpWindow);
        await using var host = new CrmHost(_db.App());

        // The per-IP limiter is a System.Threading.RateLimiting fixed window on the real monotonic clock (not the DI
        // TimeProvider), starting when the IP's partition is created by its first request. The assertion is exact
        // (attempts 1..20 pass, attempt 21 is refused) whenever the 21 requests complete within one window, which the
        // stopwatch below proves: it starts before the first request, so it never measures less than the limiter's
        // window. A window that elapsed mid-run (very slow machine) can only reset the count — it cannot cause an early
        // 429 — so that run is inconclusive and repeated on a fresh client IP (fresh partition); three inconclusive
        // runs fail the test rather than pass it.
        const int maxRuns = 3;
        for (var run = 1; ; run++)
        {
            using var client = host.NewClient();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var attempt = 1; attempt <= LoginRateLimiting.PerIpLimit; attempt++)
            {
                using var allowed = await client.LoginAsync(UnknownName(), "Not-the-password-1");
                Assert.True(
                    allowed.StatusCode == HttpStatusCode.Unauthorized,
                    $"attempt {attempt} of {LoginRateLimiting.PerIpLimit} from one IP returned {(int)allowed.StatusCode}, expected 401");
            }

            using var limited = await client.LoginAsync(UnknownName(), "Not-the-password-1");
            var elapsed = stopwatch.Elapsed;
            if (limited.StatusCode != HttpStatusCode.TooManyRequests && elapsed >= LoginRateLimiting.PerIpWindow)
            {
                Assert.True(run < maxRuns, $"{maxRuns} runs each took longer than the {LoginRateLimiting.PerIpWindow} window (last {elapsed}); the limit could not be observed");
                continue;
            }

            using var problem = await Api.AssertProblemAsync(limited, AuthContract.Problems.RateLimited);
            Assert.True(limited.Headers.RetryAfter is not null, "429 without Retry-After");
            break;
        }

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
            using var problem = await Api.AssertProblemAsync(limited, AuthContract.Problems.RateLimited);
            Assert.True(limited.Headers.RetryAfter is not null, "429 without Retry-After");
        }

        // Another account from a new IP is not affected.
        using var other = host.NewClient();
        using var otherAccount = await other.LoginAsync(UnknownName(), "Not-the-password-1");
        Assert.Equal(HttpStatusCode.Unauthorized, otherAccount.StatusCode);
    }

    private static string UnknownName() => "nobody." + Guid.CreateVersion7().ToString("N") + "@demo.alias.example";
}
