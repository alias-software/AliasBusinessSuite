using System.Net;
using System.Text.RegularExpressions;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-02: deny by default. Integration: every mapped <c>/api/v1</c> endpoint except login returns 401 without a
/// session. Architecture: every mapped <c>/api/v1</c> endpoint declares authorization (a policy) or is an explicitly
/// allow-listed anonymous endpoint; the fallback policy denies anonymous users. The endpoint table comes from the real
/// host (needs PostgreSQL because the host refuses to start without a safe database connection).
/// </summary>
public sealed partial class EndpointAuthorizationTests
{
    private static readonly string[] GetOnly = { "GET" };

    private readonly PostgresFixture _db;

    public EndpointAuthorizationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-02 the T03 endpoints are mapped")]
    public async Task T03EndpointsAreMapped()
    {
        await using var host = new CrmHost(_db.App());

        var mapped = ApiEndpoints(host.Services).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);

        Assert.All(AuthContract.Endpoints, endpoint => Assert.Contains(endpoint, mapped));
    }

    [Fact(DisplayName = "AT-M1-02 every api v1 endpoint except login returns 401 problem details without a session")]
    public async Task EveryApiEndpointExceptLoginReturns401WithoutSession()
    {
        await using var host = new CrmHost(_db.App());
        var endpoints = ApiEndpoints(host.Services).Where(e => !AuthContract.AnonymousAllowList.Contains(e.Key)).ToList();
        Assert.NotEmpty(endpoints);
        var company = await TestData.CompanyAsync(_db.App());

        var failures = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var path = RouteParameter().Replace(endpoint.Template, Guid.CreateVersion7().ToString("D"));
            using var client = host.NewClient();

            // With a company header, a garbage antiforgery token and a JSON body: authentication must come first.
            using var response = await client.SendAsync(
                new HttpMethod(endpoint.Method),
                path,
                body: endpoint.Method is "GET" or "DELETE" ? null : new { },
                company: company,
                antiforgeryToken: "not-a-token");
            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (response.StatusCode != HttpStatusCode.Unauthorized || contentType != AuthContract.ProblemJson)
            {
                failures.Add($"{endpoint.Key} -> {(int)response.StatusCode} {contentType}");
            }
        }

        Assert.Empty(failures);
    }

    [Fact(DisplayName = "AT-M1-02 login is reachable without a session")]
    public async Task LoginIsReachableWithoutSession()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = await client.LoginAsync("nobody@demo.alias.example", "Not-the-password-1");

        // Reached the login handler (generic failure), not the authorization layer or antiforgery.
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginFailed);
    }

    [Fact(DisplayName = "AT-M1-02 architecture every api v1 endpoint has an authorization policy or an allow-listed anonymous marker")]
    public async Task EveryApiEndpointHasPolicyOrAllowListedAnonymousMarker()
    {
        await using var host = new CrmHost(_db.App());
        var endpoints = ApiEndpoints(host.Services);
        Assert.NotEmpty(endpoints);

        Assert.Empty(AuthorizationViolations(endpoints));

        // The allow-list is not stale: each entry is mapped and anonymous.
        foreach (var allowed in AuthContract.AnonymousAllowList)
        {
            var endpoint = Assert.Single(endpoints, e => e.Key == allowed);
            Assert.NotNull(endpoint.Endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }

    [Fact(DisplayName = "AT-M1-02 architecture revoke-sessions requires the core.users.manage permission policy")]
    public async Task RevokeSessionsRequiresUsersManagePolicy()
    {
        await using var host = new CrmHost(_db.App());
        var revoke = Assert.Single(ApiEndpoints(host.Services), e => e.Key == "POST " + AuthContract.RevokeSessionsTemplate);

        var policies = revoke.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToList();

        Assert.Contains(AuthContract.UsersManagePolicy, policies);
        var provider = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        Assert.NotNull(await provider.GetPolicyAsync(AuthContract.UsersManagePolicy));
    }

    [Fact(DisplayName = "AT-M1-02 architecture the fallback policy is set and denies anonymous users")]
    public async Task FallbackPolicyDeniesAnonymousUsers()
    {
        await using var host = new CrmHost(_db.App());

        var fallback = host.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;

        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, r => r is DenyAnonymousAuthorizationRequirement or AssertionRequirement);
    }

    [Fact(DisplayName = "AT-M1-02 architecture check reports an api endpoint without policy and an unlisted anonymous endpoint")]
    public void ArchitectureCheckDetectsViolations()
    {
        // Self-test of the checker on synthetic endpoints, so the architecture test cannot pass vacuously.
        var bare = Synthetic("/api/v1/probe/bare");
        var anonymous = Synthetic("/api/v1/probe/anonymous", new AllowAnonymousAttribute());
        var withPolicy = Synthetic("/api/v1/probe/policy", new AuthorizeAttribute("crm.accounts.read"));

        var violations = AuthorizationViolations(new[] { bare, anonymous, withPolicy });

        Assert.Equal(2, violations.Count);
        Assert.Contains(violations, v => v.Contains("/api/v1/probe/bare", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("/api/v1/probe/anonymous", StringComparison.Ordinal));
    }

    internal sealed record ApiEndpoint(string Method, string Template, RouteEndpoint Endpoint)
    {
        public string Key => Method + " " + Template;
    }

    /// <summary>Every (method, route) under <c>/api/v1</c> mapped by the host.</summary>
    internal static List<ApiEndpoint> ApiEndpoints(IServiceProvider services)
    {
        var result = new List<ApiEndpoint>();
        foreach (var endpoint in services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var template = "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/');
            if (!template.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
            if (methods is null || methods.Count == 0)
            {
                // An /api/v1 endpoint accepting any method is itself reported (it would also accept state changes).
                result.Add(new ApiEndpoint("ANY", template, endpoint));
                continue;
            }

            result.AddRange(methods.Select(method => new ApiEndpoint(method.ToUpperInvariant(), NormaliseTemplate(template), endpoint)));
        }

        return result;
    }

    /// <summary>Violations of the AT-M1-02 architecture rule (empty = compliant).</summary>
    internal static List<string> AuthorizationViolations(IEnumerable<ApiEndpoint> endpoints)
    {
        var violations = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var metadata = endpoint.Endpoint.Metadata;
            var anonymous = metadata.GetMetadata<IAllowAnonymous>() is not null;
            var authorize = metadata.GetOrderedMetadata<IAuthorizeData>();
            var policies = metadata.GetOrderedMetadata<AuthorizationPolicy>();
            if (endpoint.Method == "ANY")
            {
                violations.Add($"{endpoint.Key}: no HTTP method restriction");
            }
            else if (anonymous)
            {
                if (!AuthContract.AnonymousAllowList.Contains(endpoint.Key))
                {
                    violations.Add($"{endpoint.Key}: anonymous but not in the allow-list");
                }
            }
            else if (authorize.Count == 0 && policies.Count == 0)
            {
                violations.Add($"{endpoint.Key}: no authorization policy");
            }
        }

        return violations;
    }

    private static ApiEndpoint Synthetic(string route, params object[] metadata)
    {
        var all = new List<object>(metadata) { new HttpMethodMetadata(GetOnly) };
        var endpoint = new RouteEndpoint(
            static _ => Task.CompletedTask,
            RoutePatternFactory.Parse(route),
            0,
            new EndpointMetadataCollection(all),
            route);
        return new ApiEndpoint("GET", route, endpoint);
    }

    /// <summary>Removes route constraints (<c>{id:guid}</c> → <c>{id}</c>) so templates compare with the contract.</summary>
    private static string NormaliseTemplate(string template) => RouteConstraint().Replace(template, "{$1}");

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)(?::[^}]*)?\}")]
    private static partial Regex RouteConstraint();
}
