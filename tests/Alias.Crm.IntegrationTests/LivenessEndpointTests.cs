using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests;

/// <summary>The CRM host starts in-process and answers the anonymous liveness probe (no database yet; T02 adds PostgreSQL).</summary>
/// <remarks>Classic constructor instead of a C# 12 primary constructor: Semgrep's C# parser cannot fully parse
/// the primary-constructor form, and the SAST gate runs with <c>--strict</c> (partial parses fail).</remarks>
public sealed class LivenessEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string LivePath = "/health/live";

    private readonly WebApplicationFactory<Program> _factory;

    public LivenessEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task LiveEndpointReturns200WithoutCredentials()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync(new Uri(LivePath, UriKind.Relative), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public void LiveEndpointIsExplicitlyMarkedAnonymous()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var live = Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText == LivePath);
        Assert.NotNull(live.Metadata.GetMetadata<IAllowAnonymous>());
    }
}
