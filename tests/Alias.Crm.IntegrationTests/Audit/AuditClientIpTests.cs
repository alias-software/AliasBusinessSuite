using System.Net;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-08 (T04 item 4, D-12 interim rule, owner confirmation pending): the client IP is taken only from the connection's
/// remote address, stored truncated (IPv4 /24, IPv6 /48, IPv4-mapped IPv6 as IPv4), never from <c>X-Forwarded-For</c>
/// without configured proxies, and is null for the <c>system:connect</c> actor. Remote addresses 10.97.x.y are used only
/// by this class.
/// </summary>
public sealed class AuditClientIpTests
{
    private readonly PostgresFixture _db;

    public AuditClientIpTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-08 the client IP of an HTTP request is stored truncated to /24 (IPv4)")]
    public async Task HttpRequestClientIpIsTruncated()
    {
        var user = await UserAsync();
        await using var host = new CrmHost(_db.App());
        using var http = IpClient.For(host, IPAddress.Parse("10.97.3.44"));

        using var response = await IpClient.LoginAsync(http, user.UserName, user.Password);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, objectId: user.Id.ToString("D"), outcome: AuditOutcomes.Success));
        Assert.Equal("10.97.3.0", row.ClientIp);
    }

    [Fact(DisplayName = "AT-M1-08 X-Forwarded-For is ignored without configured proxies (the connection address is stored)")]
    public async Task ForwardedForIsIgnored()
    {
        var user = await UserAsync();
        await using var host = new CrmHost(_db.App());
        using var http = IpClient.For(host, IPAddress.Parse("10.97.4.9"));

        using var response = await IpClient.LoginAsync(
            http,
            user.UserName,
            user.Password,
            new Dictionary<string, string> { ["X-Forwarded-For"] = "203.0.113.50", ["Forwarded"] = "for=203.0.113.51" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.LoginAction, objectId: user.Id.ToString("D"), outcome: AuditOutcomes.Success));
        Assert.Equal("10.97.4.0", row.ClientIp);
    }

    [Theory(DisplayName = "AT-M1-08 client IP truncation: IPv4 keeps /24, IPv6 keeps /48, IPv4-mapped IPv6 is treated as IPv4")]
    [InlineData("10.97.6.7", "10.97.6.0")]
    [InlineData("10.97.7.255", "10.97.7.0")]
    [InlineData("2001:db8:abcd:1234:5678:9abc:def0:1", "2001:db8:abcd::")]
    [InlineData("2001:db8:abcd::1", "2001:db8:abcd::")]
    [InlineData("::ffff:10.97.5.200", "10.97.5.0")]
    public async Task ClientIpIsTruncated(string remote, string stored)
    {
        var objectId = await AppendWithRemoteIpAsync(IPAddress.Parse(remote), "t04.ip@demo.alias.example", Guid.CreateVersion7());

        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectId));
        Assert.Equal(stored, row.ClientIp);
    }

    [Fact(DisplayName = "AT-M1-08 the client IP is null for the system:connect actor even when a remote address is known")]
    public async Task SystemConnectHasNoClientIp()
    {
        var remote = IPAddress.Parse("10.97.8.8");
        var systemObject = await AppendWithRemoteIpAsync(remote, AuditContract.SystemConnectActor, actorId: null);
        var userObject = await AppendWithRemoteIpAsync(remote, "t04.ip@demo.alias.example", Guid.CreateVersion7());

        Assert.Null(Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: systemObject)).ClientIp);

        // Control: the same remote address is recorded for a user actor, so the null above is the system-actor rule.
        Assert.Equal("10.97.8.0", Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: userObject)).ClientIp);
    }

    /// <summary>Appends one row while the scope's HTTP context (via <see cref="IHttpContextAccessor"/>) has the given remote address.</summary>
    private async Task<string> AppendWithRemoteIpAsync(IPAddress remote, string actorDisplay, Guid? actorId)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var objectId = "t04-ip-" + Guid.CreateVersion7().ToString("N");
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Connection.RemoteIpAddress = remote;
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = http;
        try
        {
            await scope.ServiceProvider.GetRequiredService<IAuditWriter>().AppendAsync(
                new AuditEntry("t04.test.ip", AuditOutcomes.Success, actorId, actorDisplay, company, "test", objectId),
                TestContext.Current.CancellationToken);
        }
        finally
        {
            accessor.HttpContext = null;
        }

        return objectId;
    }

    private async Task<TestUser> UserAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        return await AuthData.UserAsync(_db.App(), (company, reader));
    }
}
