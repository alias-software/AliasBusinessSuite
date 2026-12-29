using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-02 for the Connect endpoints (T06b): mapped with the <c>connect.sync.run</c> policy; 401 without a session, 403 plus
/// one denial row without the permission in the active company, 400 without an antiforgery token.
/// </summary>
public sealed class ConnectEndpointAuthorizationTests
{
    private readonly PostgresFixture _db;

    public ConnectEndpointAuthorizationTests(PostgresFixture db)
    {
        _db = db;
    }

    public static TheoryData<string> Endpoints { get; } = new(ConnectContract.Endpoints);

    [Theory(DisplayName = "AT-M1-02 the T06b endpoint is mapped with the connect.sync.run policy and is not anonymous")]
    [MemberData(nameof(Endpoints))]
    public async Task EndpointIsMappedWithPolicy(string endpoint)
    {
        await using var host = new CrmHost(_db.App());

        var mapped = Assert.Single(EndpointAuthorizationTests.ApiEndpoints(host.Services), e => e.Key == endpoint);

        Assert.Contains(ConnectContract.Permission, mapped.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy));
        Assert.Null(mapped.Endpoint.Metadata.GetMetadata<IAllowAnonymous>());
    }

    [Theory(DisplayName = "AT-M1-02 a mapped T06b endpoint returns 401 without a session")]
    [MemberData(nameof(Endpoints))]
    public async Task WithoutSessionIs401(string endpoint)
    {
        await using var host = new CrmHost(_db.App());
        AssertMapped(host, endpoint);
        using var client = host.NewClient();

        using var response = await SendAsync(client, endpoint, await TestData.CompanyAsync(_db.App()));

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Unauthenticated);
    }

    [Theory(DisplayName = "AT-M1-02 a SalesRep without connect.sync.run gets 403 and one denial row naming the permission")]
    [MemberData(nameof(Endpoints))]
    public async Task SalesRepIs403AndAudited(string endpoint)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var salesRep = await AuthData.RoleAsync(_db.App(), CrmPermissions.AccountsRead, CrmPermissions.AccountsCreate);
        var manager = await AuthData.RoleAsync(_db.App(), ConnectContract.Permission);

        // The permission held in B must not count in A.
        var user = await AuthData.UserAsync(_db.App(), (company, salesRep), (companyB, manager));
        await using var host = new CrmHost(_db.App());
        AssertMapped(host, endpoint);
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await SendAsync(client, endpoint, company);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, company));
        Assert.Equal(ConnectContract.Permission, denial.ObjectId);
    }

    [Fact(DisplayName = "AT-M1-02 a start without an antiforgery token is 400 and starts nothing")]
    public async Task StartWithoutAntiforgeryIs400()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        AssertMapped(s.Host, "POST " + ConnectContract.SyncRuns);
        var connection = await s.ConnectionAsync();

        using var response = await s.Client.SendAsync(
            HttpMethod.Post, ConnectContract.SyncRuns, ConnectApi.Body(connection), s.Company, antiforgery: false);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.AntiforgeryInvalid);
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
    }

    [Fact(DisplayName = "AT-M1-02 without an active company a start is 403 and starts nothing")]
    public async Task WithoutActiveCompanyIs403()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        AssertMapped(s.Host, "POST " + ConnectContract.SyncRuns);
        var connection = await s.ConnectionAsync();

        using var response = await ConnectApi.PostAsync(s.Client, null, ConnectApi.Body(connection));

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        Assert.Empty(await s.RunsAsync(connection));
    }

    /// <summary>The fallback policy answers 401/403 for unmapped paths too: without this check the tests would pass vacuously.</summary>
    private static void AssertMapped(CrmHost host, string endpoint) =>
        Assert.Contains(endpoint, EndpointAuthorizationTests.ApiEndpoints(host.Services).Select(e => e.Key));

    private static Task<HttpResponseMessage> SendAsync(ApiClient client, string endpoint, Guid company)
    {
        var parts = endpoint.Split(' ', 2);
        var path = parts[1].Replace("{id}", Guid.CreateVersion7().ToString("D"), StringComparison.Ordinal);
        return client.SendAsync(
            new HttpMethod(parts[0]), path, parts[0] == "POST" ? ConnectApi.Body(Guid.CreateVersion7()) : null, company);
    }
}
