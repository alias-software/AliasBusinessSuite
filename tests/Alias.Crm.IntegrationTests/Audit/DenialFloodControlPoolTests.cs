using System.Globalization;
using System.Net;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// S-05 (security review round 2 F-02, F-03; QA gap: throttle warning log): anonymous and authenticated actors use separate
/// partition pools, so an anonymous flood that fills its pool and exhausts its overflow does not suppress a signed-in
/// actor's denials, and entering overflow mode is logged (EventId 4103); every failed login is keyed on a keyed hash of the
/// submitted name (known or not), so a junk-name flood from the same network does not hide attempts on an account and
/// known and unknown names get the same decisions; the first suppressed denial of a window logs one warning (EventId
/// 4101). Remote addresses 10.97.x.y are used only by this class.
/// </summary>
public sealed class DenialFloodControlPoolTests
{
    private const string PoolAction = "t04.test.pool";

    private readonly PostgresFixture _db;

    public DenialFloodControlPoolTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "S-05 F-02 an anonymous flood filling the anonymous pool and its overflow does not suppress an authenticated actor's first denials; overflow mode is logged")]
    public async Task AnonymousFloodDoesNotSuppressAuthenticatedDenials()
    {
        var companies = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            companies.Add(await TestData.CompanyAsync(_db.App()));
        }

        var user = Guid.CreateVersion7();
        var logs = new CapturingLoggerProvider();
        var settings = new Dictionary<string, string>
        {
            [AuditContract.Settings.PermitLimit] = "2",
            [AuditContract.Settings.MaxPartitions] = "2",
        };
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<ILoggerProvider>(logs), settings);
        using var scope = AuditData.Scope(host, companyId: null);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();

        // Without an HTTP request the company is part of the key: companies 0-1 fill the anonymous pool, 2-5 share its
        // overflow limiter for the action (2 writes, 1 throttled row, then nothing).
        for (var i = 0; i < 6; i++)
        {
            await audit.AppendDenialAsync(new AuditEntry(PoolAction, AuditOutcomes.Denied, null, AuditActors.Anonymous, companies[i]));
        }

        await audit.AppendDenialAsync(new AuditEntry(PoolAction, AuditOutcomes.Denied, user, "t04.pool@demo.alias.example", companies[6]));
        await audit.AppendDenialAsync(new AuditEntry(PoolAction, AuditOutcomes.Denied, user, "t04.pool@demo.alias.example", companies[6]));

        Assert.Equal(2, (await AuditData.RowsAsync(_db.Admin(), PoolAction, user, companies[6])).Count);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, user));
        Assert.Contains(logs.Entries, e => e.StartsWith("Warning AuditDenialFloodOverflow ", StringComparison.Ordinal) && e.Contains("anonymous", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "S-05 F-02 anonymous IPv6 clients are keyed on their /32: two /48 networks of one /32 trying the same name share one key, while each row stores its /48")]
    public async Task AnonymousIpv6KeysUseTheSlash32()
    {
        var name = $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example";
        await using var host = new CrmHost(_db.App(), settings: new Dictionary<string, string> { [AuditContract.Settings.PermitLimit] = "3" });
        using var first = IpClient.For(host, IPAddress.Parse("2001:db8:97a::5"));
        using var second = IpClient.For(host, IPAddress.Parse("2001:db8:97b::5"));

        foreach (var http in new[] { first, second })
        {
            for (var i = 0; i < 3; i++)
            {
                using var response = await IpClient.LoginAsync(http, name, "Not-the-password-1");
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }

        Assert.Equal(3, (await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, outcome: AuditOutcomes.Denied, clientIp: "2001:db8:97a::")).Count);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, outcome: AuditOutcomes.Denied, clientIp: "2001:db8:97b::"));
        var throttled = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, clientIp: "2001:db8:97b::"));
        Assert.Null(throttled.ActorId);
    }

    [Fact(DisplayName = "S-05 F-03 failed logins on one account are not hidden by a junk-name flood from the same network (each name has its own key)")]
    public async Task LoginDenialsForAnAccountAreNotHiddenByJunkNames()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var victim = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var http = IpClient.For(host, IPAddress.Parse("10.97.3.5"));

        for (var i = 0; i < 12; i++)
        {
            using var junk = await IpClient.LoginAsync(http, $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example", "Not-the-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, junk.StatusCode);
        }

        for (var i = 0; i < 3; i++)
        {
            using var wrong = await IpClient.LoginAsync(http, victim.UserName, "Not-the-password-2");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        // Each junk name's first denial is written (a real attempt each); the victim's three attempts too.
        var networkRows = await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, outcome: AuditOutcomes.Denied, clientIp: "10.97.3.0");
        Assert.Equal(12, networkRows.Count(r => r.ObjectId is null));
        Assert.Equal(3, networkRows.Count(r => r.ObjectId == victim.Id.ToString("D")));
    }

    [Fact(DisplayName = "S-05 scan: failed logins with a known and an unknown user name from the same network get identical flood decisions (no enumeration)")]
    public async Task KnownAndUnknownNamesGetTheSameDecisions()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var known = await AuthData.UserAsync(_db.App(), (company, reader));
        var unknown = $"t04.absent.{Guid.CreateVersion7():N}@demo.alias.example";

        var knownRows = await FloodThenRepeatAsync("10.97.5.5", known.UserName);
        var unknownRows = await FloodThenRepeatAsync("10.97.6.5", unknown);

        // Per attempt on the subject name, the same decision: 3 written (PermitLimit), then a throttled row and nothing.
        Assert.Equal(4 + 3, knownRows);
        Assert.Equal(knownRows, unknownRows);
    }

    /// <summary>
    /// On a fresh host with PermitLimit 3: 4 junk-name failures from <paramref name="ip"/>, then 5 failures with
    /// <paramref name="userName"/>; returns the login denial rows stored for that network.
    /// </summary>
    private async Task<int> FloodThenRepeatAsync(string ip, string userName)
    {
        await using var host = new CrmHost(_db.App(), settings: new Dictionary<string, string> { [AuditContract.Settings.PermitLimit] = "3" });
        using var http = IpClient.For(host, IPAddress.Parse(ip));
        for (var i = 0; i < 4; i++)
        {
            using var junk = await IpClient.LoginAsync(http, $"t04.inconnu.{Guid.CreateVersion7():N}@demo.alias.example", "Not-the-password-1");
            Assert.Equal(HttpStatusCode.Unauthorized, junk.StatusCode);
        }

        for (var i = 0; i < 5; i++)
        {
            using var attempt = await IpClient.LoginAsync(http, userName, "Not-the-password-2");
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        var network = ClientIpTruncationOf(ip);
        return (await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, outcome: AuditOutcomes.Denied, clientIp: network)).Count;
    }

    private static string ClientIpTruncationOf(string ipv4) => ipv4[..ipv4.LastIndexOf('.')] + ".0";

    [Fact(DisplayName = "S-05 QA the first suppressed denial of a window logs one AuditDenialsThrottled warning (EventId 4101); later ones log nothing")]
    public async Task ThrottleWarningIsLoggedOnce()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var actor = Guid.CreateVersion7();
        var logs = new CapturingLoggerProvider();
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<ILoggerProvider>(logs));
        using var scope = AuditData.Scope(host, companyId: null);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();

        for (var i = 0; i < AuditContract.DenialPermitLimit + 5; i++)
        {
            await audit.AppendDenialAsync(new AuditEntry(
                "t04.test.throttle_log",
                AuditOutcomes.Denied,
                actor,
                "t04.throttle@demo.alias.example",
                company,
                "test",
                "attempt-" + i.ToString(CultureInfo.InvariantCulture)));
        }

        var warning = Assert.Single(logs.Entries, e => e.Contains(" AuditDenialsThrottled ", StringComparison.Ordinal));
        Assert.StartsWith("Warning ", warning, StringComparison.Ordinal);
        Assert.Contains("t04.test.throttle_log", warning, StringComparison.Ordinal);
        Assert.Contains(actor.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        var throttled = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, actor));
        Assert.Equal("t04.test.throttle_log", AuditData.ParseObject(throttled.Changes).GetProperty("action").GetString());
        Assert.False(AuditData.ParseObject(throttled.Changes).TryGetProperty("suppressed", out var suppressed) && suppressed.ValueKind != JsonValueKind.Null);
    }
}
