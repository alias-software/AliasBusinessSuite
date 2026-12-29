using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// S-05 (T03 security review; T04 item 5): denial audits are flood-controlled per (action, actor — or the truncated client
/// IP for anonymous actors —, company): at most 10 rows per key per 60 s, plus one <c>core.audit.denials_throttled</c> row
/// for the first suppressed denial of a window; other keys are unaffected; rows resume after the window; success rows are
/// never suppressed; the number of keys is bounded. Failed logins are also keyed per submitted name (F-03), so the
/// anonymous network key is shown with one repeated name and, for distinct names, with the per-network aggregate ceiling
/// (MaxPartitionsPerActor × PermitLimit written rows per window). Responses are unchanged. The limiter is single-host state on the real
/// monotonic clock (System.Threading.RateLimiting), so the window test uses a short configured window and a stopwatch:
/// a phase that does not fit in one window is reported as inconclusive (failed), never passed. Remote addresses 10.98.x.y
/// are used only by this class.
/// </summary>
public sealed class DenialFloodControlTests
{
    private readonly PostgresFixture _db;

    public DenialFloodControlTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "S-05 50 forbidden requests from one user within 60 s write 10 denial rows plus one denials_throttled row, and all are answered 403")]
    public async Task FloodFromOneUserIsCapped()
    {
        var (company, flooder, _) = await CompanyWithUsersAsync();
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(flooder);

        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++)
        {
            using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.True(stopwatch.Elapsed < AuditContract.DenialWindow, $"inconclusive: 50 requests took {stopwatch.Elapsed}, longer than one window");
        Assert.Equal(AuditContract.DenialPermitLimit, (await DenialsAsync(flooder.Id, company)).Count);
        var throttled = Assert.Single(await ThrottledAsync(company));
        Assert.Equal(AuditOutcomes.Denied, throttled.Outcome);
        Assert.Equal(flooder.Id, throttled.ActorId);
        Assert.Equal(AuditContract.AuthorizationDeniedAction, ThrottledActionOf(throttled));
    }

    [Fact(DisplayName = "S-05 another user's denials are not affected by one user's flood")]
    public async Task OtherUserIsUnaffected()
    {
        var (company, flooder, other) = await CompanyWithUsersAsync();
        await using var host = new CrmHost(_db.App());
        using var flooderClient = host.NewClient();
        using var otherClient = host.NewClient();
        await flooderClient.StartSessionAsync(flooder);
        await otherClient.StartSessionAsync(other);

        for (var i = 0; i < 20; i++)
        {
            using var response = await flooderClient.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);
        }

        for (var i = 0; i < 3; i++)
        {
            using var response = await otherClient.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(AuditContract.DenialPermitLimit, (await DenialsAsync(flooder.Id, company)).Count);
        Assert.Equal(3, (await DenialsAsync(other.Id, company)).Count);
        Assert.DoesNotContain(await ThrottledAsync(company), r => r.ActorId == other.Id);
    }

    [Fact(DisplayName = "S-05 after the window denial rows resume, and the next window writes its own denials_throttled row")]
    public async Task RowsResumeAfterTheWindow()
    {
        const int limit = 3;
        var window = TimeSpan.FromSeconds(4);
        var (company, flooder, _) = await CompanyWithUsersAsync();
        await using var host = new CrmHost(_db.App(), settings: Settings(limit, window));
        using var client = host.NewClient();
        await client.StartSessionAsync(flooder);

        // The partition (and its first window) starts at the first denial, after this stopwatch starts.
        var sinceFirst = Stopwatch.StartNew();
        await DenyAsync(client, company, 5);
        Assert.True(sinceFirst.Elapsed < window, $"inconclusive: phase 1 took {sinceFirst.Elapsed}, longer than the {window} window");
        Assert.Equal(limit, (await DenialsAsync(flooder.Id, company)).Count);
        Assert.Single(await ThrottledAsync(company));

        // Start phase 2 one second into the second window.
        var phase2Start = window + TimeSpan.FromSeconds(1);
        if (sinceFirst.Elapsed < phase2Start)
        {
            await Task.Delay(phase2Start - sinceFirst.Elapsed, TestContext.Current.CancellationToken);
        }

        var phase2 = Stopwatch.StartNew();
        await DenyAsync(client, company, 5);
        Assert.True(phase2.Elapsed < window - TimeSpan.FromSeconds(1), $"inconclusive: phase 2 took {phase2.Elapsed}");
        Assert.Equal(2 * limit, (await DenialsAsync(flooder.Id, company)).Count);
        Assert.Equal(2, (await ThrottledAsync(company)).Count);
    }

    [Fact(DisplayName = "S-05 success rows are never suppressed, even for a user whose denials are being throttled")]
    public async Task SuccessRowsAreNeverSuppressed()
    {
        const int limit = 2;
        var company = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, manager));
        var target = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App(), settings: Settings(limit, AuditContract.DenialWindow));
        using var client = host.NewClient();
        await client.StartSessionAsync(admin);

        await DenyAsync(client, company, 5);
        for (var i = 0; i < 3 * limit; i++)
        {
            using var response = await client.RevokeSessionsAsync(target.Id, company);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(limit, (await DenialsAsync(admin.Id, company)).Count);
        Assert.Equal(
            3 * limit,
            (await AuditData.RowsAsync(_db.Admin(), AuthContract.RevokeSessionsAuditAction, admin.Id, company, outcome: AuditOutcomes.Success)).Count);
    }

    [Fact(DisplayName = "S-05 AppendDenialAsync applies flood control per key: 12 denials write 10 rows and one throttled row; another company is another key")]
    public async Task AppendDenialIsFloodControlledPerKey()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var actor = Guid.CreateVersion7();
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyId: null);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();

        for (var i = 0; i < 12; i++)
        {
            await audit.AppendDenialAsync(Denial(actor, companyA, i));
        }

        await audit.AppendDenialAsync(Denial(actor, companyB, 0));

        Assert.Equal(AuditContract.DenialPermitLimit, (await AuditData.RowsAsync(_db.Admin(), "t04.test.flood", actor, companyA)).Count);
        var throttled = Assert.Single(await ThrottledAsync(companyA));
        Assert.Equal("t04.test.flood", ThrottledActionOf(throttled));
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), "t04.test.flood", actor, companyB));
        Assert.Empty(await ThrottledAsync(companyB));
    }

    [Fact(DisplayName = "S-05 anonymous denials are keyed on the truncated client IP: one name tried from three addresses of one /24 is capped at PermitLimit rows plus one throttled row, another /24 is unaffected")]
    public async Task AnonymousDenialsAreKeyedOnTruncatedIp()
    {
        // Failed logins are keyed per submitted name (F-03), so the /24 is shown with ONE repeated name. PermitLimit 3: the
        // per-account login limiter (10 attempts per name per 5 min, answered 429 without a denial row) leaves room for the
        // 2 + 2 + 2 + 3 attempts below. A key per full address would write 2 rows per address of 10.98.1.0/24 (6, no
        // throttled row) instead of 3 rows and one throttled row.
        const int limit = 3;
        var name = $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example";
        await using var host = new CrmHost(_db.App(), settings: Settings(limit, AuditContract.DenialWindow));
        using var first = IpClient.For(host, IPAddress.Parse("10.98.1.5"));
        using var sameNetwork = IpClient.For(host, IPAddress.Parse("10.98.1.77"));
        using var sameNetworkToo = IpClient.For(host, IPAddress.Parse("10.98.1.200"));
        using var otherNetwork = IpClient.For(host, IPAddress.Parse("10.98.2.5"));

        var stopwatch = Stopwatch.StartNew();
        await FailedLoginsAsync(first, name, 2);
        await FailedLoginsAsync(sameNetwork, name, 2);
        await FailedLoginsAsync(sameNetworkToo, name, 2);
        await FailedLoginsAsync(otherNetwork, name, limit);
        Assert.True(stopwatch.Elapsed < AuditContract.DenialWindow, $"inconclusive: the attempts took {stopwatch.Elapsed}, longer than one window");

        Assert.Equal(limit, (await LoginDenialsAsync("10.98.1.0")).Count);
        var throttled = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, clientIp: "10.98.1.0"));
        Assert.Null(throttled.ActorId);
        Assert.Equal(AuditContract.LoginAction, ThrottledActionOf(throttled));

        // Same name, another /24: its own key, all written, nothing throttled.
        Assert.Equal(limit, (await LoginDenialsAsync("10.98.2.0")).Count);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, clientIp: "10.98.2.0"));
    }

    [Fact(DisplayName = "S-05 anonymous denials with distinct names from three addresses of one /24 share one aggregate ceiling (MaxPartitionsPerActor x PermitLimit rows plus one throttled row); another /24 is unaffected")]
    public async Task AnonymousDistinctNamesFromOneNetworkShareTheAggregateCeiling()
    {
        // PermitLimit 2, MaxPartitionsPerActor 3: aggregate limit 6 written rows per (action, network, no company) per window.
        // A key per full address would give each address its own aggregate: all 10 names written, no throttled row.
        const int limit = 2;
        const int perActor = 3;
        const int aggregateLimit = perActor * limit;
        var settings = new Dictionary<string, string>(Settings(limit, AuditContract.DenialWindow))
        {
            [AuditContract.Settings.MaxPartitionsPerActor] = perActor.ToString(CultureInfo.InvariantCulture),
        };
        await using var host = new CrmHost(_db.App(), settings: settings);
        HttpClient[] network =
        {
            IpClient.For(host, IPAddress.Parse("10.98.3.5")),
            IpClient.For(host, IPAddress.Parse("10.98.3.77")),
            IpClient.For(host, IPAddress.Parse("10.98.3.200")),
        };
        using var otherNetwork = IpClient.For(host, IPAddress.Parse("10.98.4.5"));

        try
        {
            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                await FailedLoginsAsync(network[i % network.Length], $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example", 1);
            }

            for (var i = 0; i < limit; i++)
            {
                await FailedLoginsAsync(otherNetwork, $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example", 1);
            }

            Assert.True(stopwatch.Elapsed < AuditContract.DenialWindow, $"inconclusive: the attempts took {stopwatch.Elapsed}, longer than one window");
        }
        finally
        {
            foreach (var http in network)
            {
                http.Dispose();
            }
        }

        Assert.Equal(aggregateLimit, (await LoginDenialsAsync("10.98.3.0")).Count);
        var throttled = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, clientIp: "10.98.3.0"));
        Assert.Null(throttled.ActorId);
        Assert.Equal(AuditContract.LoginAction, ThrottledActionOf(throttled));

        Assert.Equal(limit, (await LoginDenialsAsync("10.98.4.0")).Count);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, clientIp: "10.98.4.0"));
    }

    [Fact(DisplayName = "S-05 when the partition bound is reached further keys share a per-action limiter (memory stays bounded)")]
    public async Task PartitionBoundCapsFurtherKeys()
    {
        const int limit = 2;
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var users = new List<TestUser>();
        for (var i = 0; i < 7; i++)
        {
            users.Add(await AuthData.UserAsync(_db.App(), (company, reader)));
        }

        var settings = new Dictionary<string, string>(Settings(limit, AuditContract.DenialWindow))
        {
            [AuditContract.Settings.MaxPartitions] = "1",
        };
        await using var host = new CrmHost(_db.App(), settings: settings);
        foreach (var user in users)
        {
            using var client = host.NewClient();
            await client.LoginOkAsync(user);
            await DenyAsync(client, company, 1);
        }

        // users[0] takes the only partition; without the bound each of the 6 others would write its single row.
        var overflowRows = 0;
        foreach (var user in users.Skip(1))
        {
            overflowRows += (await DenialsAsync(user.Id, company)).Count;
        }

        Assert.InRange(overflowRows, 1, users.Count - 2);
        Assert.NotEmpty(await ThrottledAsync(company));
    }

    private static Dictionary<string, string> Settings(int limit, TimeSpan window) => new()
    {
        [AuditContract.Settings.PermitLimit] = limit.ToString(CultureInfo.InvariantCulture),
        [AuditContract.Settings.Window] = window.ToString("c", CultureInfo.InvariantCulture),
    };

    private static AuditEntry Denial(Guid actor, Guid company, int i) =>
        new("t04.test.flood", AuditOutcomes.Denied, actor, "t04.flood@demo.alias.example", company, "test", "attempt-" + i.ToString(CultureInfo.InvariantCulture));

    /// <summary>Forbidden requests (the user lacks <c>core.audit.read</c>): each is a <c>core.authorization.denied</c> denial.</summary>
    private static async Task DenyAsync(ApiClient client, Guid company, int count)
    {
        for (var i = 0; i < count; i++)
        {
            using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    /// <summary>Failed logins with <paramref name="userName"/> (unknown): each is answered 401 (never 429).</summary>
    private static async Task FailedLoginsAsync(HttpClient http, string userName, int count)
    {
        for (var i = 0; i < count; i++)
        {
            using var response = await IpClient.LoginAsync(http, userName, "Not-the-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private Task<List<AuditRow>> LoginDenialsAsync(string clientIp) =>
        AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, outcome: AuditOutcomes.Denied, clientIp: clientIp);

    private Task<List<AuditRow>> DenialsAsync(Guid actor, Guid company) =>
        AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, actor, company, outcome: AuditOutcomes.Denied);

    private Task<List<AuditRow>> ThrottledAsync(Guid company) =>
        AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, companyId: company);

    private static string? ThrottledActionOf(AuditRow row)
    {
        var changes = AuditData.ParseObject(row.Changes);
        return changes.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String ? action.GetString() : null;
    }

    private async Task<(Guid Company, TestUser Flooder, TestUser Other)> CompanyWithUsersAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        return (company, await AuthData.UserAsync(_db.App(), (company, reader)), await AuthData.UserAsync(_db.App(), (company, reader)));
    }
}
