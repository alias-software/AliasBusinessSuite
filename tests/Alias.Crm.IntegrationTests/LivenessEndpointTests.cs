using System.Net;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests;

/// <summary>
/// The CRM host starts in-process and answers the anonymous liveness probe. Since T03 the host refuses to start without
/// a safe <c>alias_app</c> connection (AT-M1-18 startup assertions), so it runs on the test database.
/// </summary>
/// <remarks>Classic constructor instead of a C# 12 primary constructor: Semgrep's C# parser cannot fully parse
/// the primary-constructor form, and the SAST gate runs with <c>--strict</c> (partial parses fail).</remarks>
public sealed class LivenessEndpointTests
{
    private const string LivePath = "/health/live";

    private readonly PostgresFixture _db;

    public LivenessEndpointTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task LiveEndpointReturns200WithoutCredentials()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, LivePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task LiveEndpointIsExplicitlyMarkedAnonymous()
    {
        await using var host = new CrmHost(_db.App());
        var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var live = Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText == LivePath);
        Assert.NotNull(live.Metadata.GetMetadata<IAllowAnonymous>());
    }
}
