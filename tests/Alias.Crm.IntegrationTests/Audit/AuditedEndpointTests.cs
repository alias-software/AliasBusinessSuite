using Alias.Core.AspNetCore.Audit;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// ADR-0006 "a test that every state-changing endpoint emits an audit event" (review gate #2, G2-06): every endpoint that is
/// not a GET declares its audit action, and calling it writes that event. A new endpoint fails here until it has both a
/// declaration and a call in <see cref="Calls"/>.
/// </summary>
public sealed class AuditedEndpointTests
{
    /// <summary>
    /// Endpoints that change nothing worth an event, "METHOD /route" → the reason. Empty today; adding one needs a security
    /// review.
    /// </summary>
    private static readonly Dictionary<string, string> AllowList = new(StringComparer.Ordinal);

    private static readonly string[] PostOnly = { "POST" };

    /// <summary>One successful call per endpoint; it returns the user who made it.</summary>
    private static readonly Dictionary<string, Func<PostgresFixture, Task<Guid>>> Calls = NewCalls();

    private readonly PostgresFixture _db;

    public AuditedEndpointTests(PostgresFixture db)
    {
        _db = db;
    }

    public static TheoryData<string> Endpoints()
    {
        var data = new TheoryData<string>();
        foreach (var endpoint in Calls.Keys)
        {
            data.Add(endpoint);
        }

        return data;
    }

    [Fact(DisplayName = "G2-06 architecture every api v1 endpoint that is not a GET declares its audit action, or is on the reasoned allow-list")]
    public async Task EveryWriteDeclaresItsAction()
    {
        await using var host = new CrmHost(_db.App());
        var endpoints = EndpointAuthorizationTests.ApiEndpoints(host.Services);
        Assert.Contains(endpoints, static e => e.Method != "GET");

        Assert.Empty(Undeclared(endpoints));

        Assert.All(AllowList, allowed =>
        {
            Assert.Contains(endpoints, e => e.Key == allowed.Key);
            Assert.False(string.IsNullOrWhiteSpace(allowed.Value));
        });
    }

    [Fact(DisplayName = "G2-06 architecture the check reports a write without an audit action, whatever its method")]
    public void CheckDetectsAnUndeclaredWrite()
    {
        var undeclared = Undeclared(new[]
        {
            Synthetic("POST", "/api/v1/probe/bare"),
            Synthetic("ANY", "/api/v1/probe/any"),
            Synthetic("GET", "/api/v1/probe/read"),
            Synthetic("POST", "/api/v1/probe/declared", new AuditActionMetadata("probe.thing.changed"))
        });

        Assert.Equal(new[] { "POST /api/v1/probe/bare", "ANY /api/v1/probe/any" }, undeclared);
    }

    [Fact(DisplayName = "G2-06 every endpoint that declares an audit action is called by the test below")]
    public async Task EveryDeclaredEndpointIsCalled()
    {
        await using var host = new CrmHost(_db.App());

        var declared = EndpointAuthorizationTests.ApiEndpoints(host.Services)
            .Where(static e => e.Endpoint.Metadata.GetMetadata<AuditActionMetadata>() is not null)
            .Select(static e => e.Key);

        Assert.Equal(declared.Order(StringComparer.Ordinal), Calls.Keys.Order(StringComparer.Ordinal));
    }

    [Theory(DisplayName = "G2-06 AT-M1-08 a successful call writes exactly one event with the action the endpoint declares")]
    [MemberData(nameof(Endpoints))]
    public async Task CallWritesTheDeclaredEvent(string endpoint)
    {
        await using var host = new CrmHost(_db.App());
        var mapped = Assert.Single(EndpointAuthorizationTests.ApiEndpoints(host.Services), e => e.Key == endpoint);
        var action = mapped.Endpoint.Metadata.GetMetadata<AuditActionMetadata>()?.Action;
        Assert.NotNull(action);

        var user = await Calls[endpoint](_db);

        Assert.Single(await AuditData.RowsAsync(_db.Admin(), action, actorId: user, outcome: AuditOutcomes.Success));
    }

    private static List<string> Undeclared(IEnumerable<EndpointAuthorizationTests.ApiEndpoint> endpoints) =>
        endpoints
            .Where(static e => e.Method != "GET" && e.Endpoint.Metadata.GetMetadata<AuditActionMetadata>() is null)
            .Select(static e => e.Key)
            .Where(static key => !AllowList.ContainsKey(key))
            .ToList();

    private static EndpointAuthorizationTests.ApiEndpoint Synthetic(string method, string route, params object[] metadata)
    {
        var all = new List<object>(metadata) { new HttpMethodMetadata(PostOnly) };
        var endpoint = new RouteEndpoint(
            static _ => Task.CompletedTask,
            RoutePatternFactory.Parse(route),
            0,
            new EndpointMetadataCollection(all),
            route);
        return new EndpointAuthorizationTests.ApiEndpoint(method, route, endpoint);
    }

    private static Dictionary<string, Func<PostgresFixture, Task<Guid>>> NewCalls()
    {
        var calls = new Dictionary<string, Func<PostgresFixture, Task<Guid>>>(StringComparer.Ordinal);
        calls["POST " + AuthContract.Login] = async db =>
        {
            var user = await MemberAsync(db);
            await using var host = new CrmHost(db.App());
            using var client = host.NewClient();
            await client.LoginOkAsync(user);
            return user.Id;
        };
        calls["POST " + AuthContract.Logout] = async db =>
        {
            var user = await MemberAsync(db);
            await using var host = new CrmHost(db.App());
            using var client = host.NewClient();
            await client.StartSessionAsync(user);
            using var response = await client.LogoutAsync();
            AssertSuccess(response);
            return user.Id;
        };
        calls["POST " + AuthContract.RevokeSessionsTemplate] = async db =>
        {
            var company = await TestData.CompanyAsync(db.App());
            var role = await AuthData.RoleAsync(db.App(), AuthContract.UsersManagePolicy);
            var user = await AuthData.UserAsync(db.App(), (company, role));
            var target = await AuthData.UserAsync(db.App(), (company, role));
            await using var host = new CrmHost(db.App());
            using var client = host.NewClient();
            await client.StartSessionAsync(user);
            using var response = await client.RevokeSessionsAsync(target.Id, company);
            AssertSuccess(response);
            return user.Id;
        };
        calls["POST " + AccountsContract.Accounts] = async db =>
        {
            await using var session = await AccountsApi.SalesRepAsync(db);
            using var response = await AccountsApi.CreateAsync(session.Client, session.Company, AccountsApi.Body());
            AssertSuccess(response);
            return session.User.Id;
        };
        calls["POST " + ConnectContract.SyncRuns] = async db =>
        {
            await using var session = await ConnectSession.StartAsync(db);
            using var response = await session.StartRunAsync(await session.ConnectionAsync());
            AssertSuccess(response);
            return session.User.Id;
        };
        return calls;
    }

    private static async Task<TestUser> MemberAsync(PostgresFixture db)
    {
        var company = await TestData.CompanyAsync(db.App());
        return await AuthData.UserAsync(db.App(), (company, await AuthData.RoleAsync(db.App(), AccountsContract.ReadPermission)));
    }

    private static void AssertSuccess(HttpResponseMessage response) =>
        Assert.True(response.IsSuccessStatusCode, $"the call answered {(int)response.StatusCode}");
}
