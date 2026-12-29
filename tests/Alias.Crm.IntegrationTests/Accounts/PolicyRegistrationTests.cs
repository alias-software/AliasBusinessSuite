using System.Reflection;
using Alias.Connect.Abstractions;
using Alias.Core.AspNetCore;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Identity;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Seed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// T03 code review N-06 (T05 brief item 7): a host fails at start-up when an endpoint names a policy that is not a
/// registered permission (negative test on a minimal host built with the shared <c>AddAliasWebSecurity</c> /
/// <c>UseAliasWebSecurity</c>); in the real CRM host every endpoint policy is registered and every registered permission is
/// granted to at least one seeded role (with a synthetic negative self-test of that check). Also AT-M1-02 for the T05
/// endpoints.
/// </summary>
public sealed class PolicyRegistrationTests
{
    private const string ProbePath = "/api/v1/t05-probe/policy";

    private readonly PostgresFixture _db;

    public PolicyRegistrationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "T05 N-06 a host whose endpoint requires an unregistered permission fails at start-up and names the policy")]
    public async Task UnregisteredPolicyFailsStartup()
    {
        const string Typo = "crm.accounts.raed";
        await using var app = MinimalHost(new[] { CrmPermissions.AccountsRead }, Typo);

        var exception = await Record.ExceptionAsync(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.True(exception is not null, "the host started although an endpoint requires the unregistered policy " + Typo);
        Assert.Contains(Typo, FullMessage(exception), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "T05 N-06 positive control: the same minimal host starts when the endpoint's permission is registered")]
    public async Task RegisteredPolicyStarts()
    {
        await using var app = MinimalHost(new[] { CrmPermissions.AccountsRead }, CrmPermissions.AccountsRead);

        await app.StartAsync(TestContext.Current.CancellationToken);

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "T05 N-06 every endpoint policy of the CRM host is registered and every registered permission is granted to a seeded role")]
    public async Task EveryPolicyIsRegisteredAndGranted()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient(); // starts the host
        var provider = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var endpointPolicies = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .SelectMany(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>())
            .Select(a => a.Policy)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Contains(CrmPermissions.AccountsCreate, endpointPolicies);
        Assert.Contains(CrmPermissions.AccountsRead, endpointPolicies);

        var candidates = PermissionConstants().Concat(endpointPolicies).Where(p => p != AliasSession.AuthenticatedPolicy).Distinct(StringComparer.Ordinal);
        var registered = new List<string>();
        foreach (var name in candidates)
        {
            var policy = await provider.GetPolicyAsync(name);
            if (policy is not null && policy.Requirements.OfType<PermissionRequirement>().Any(r => r.Permission == name))
            {
                registered.Add(name);
            }
        }

        var granted = SyntheticSeeder.RoleCatalogue.Values.SelectMany(p => p).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(CatalogueViolations(endpointPolicies.Where(p => p != AliasSession.AuthenticatedPolicy), registered, granted));
    }

    [Fact(DisplayName = "T05 N-06 the catalogue check reports an unregistered endpoint policy and a permission no seeded role holds")]
    public void CatalogueCheckDetectsViolations()
    {
        var endpointPolicies = new List<string> { "crm.accounts.read", "crm.accounts.raed" };
        var registered = new List<string> { "crm.accounts.read", "crm.accounts.export" };
        var granted = new HashSet<string>(StringComparer.Ordinal) { "crm.accounts.read" };

        var violations = CatalogueViolations(endpointPolicies, registered, granted);

        Assert.Equal(2, violations.Count);
        Assert.Contains(violations, v => v.Contains("crm.accounts.raed", StringComparison.Ordinal) && v.Contains("not registered", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("crm.accounts.export", StringComparison.Ordinal) && v.Contains("no seeded role", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "AT-M1-02 the T05 endpoints are mapped")]
    public async Task T05EndpointsAreMapped()
    {
        await using var host = new CrmHost(_db.App());

        var mapped = EndpointAuthorizationTests.ApiEndpoints(host.Services).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);

        Assert.All(AccountsContract.Endpoints, endpoint => Assert.Contains(endpoint, mapped));
    }

    [Theory(DisplayName = "AT-M1-02 architecture the accounts endpoints require their permission policy")]
    [InlineData("POST " + AccountsContract.Accounts, AccountsContract.CreatePermission)]
    [InlineData("GET " + AccountsContract.Accounts, AccountsContract.ReadPermission)]
    [InlineData("GET " + AccountsContract.AccountTemplate, AccountsContract.ReadPermission)]
    public async Task AccountsEndpointsRequireTheirPolicy(string endpoint, string permission)
    {
        await using var host = new CrmHost(_db.App());

        var mapped = Assert.Single(EndpointAuthorizationTests.ApiEndpoints(host.Services), e => e.Key == endpoint);

        Assert.Contains(permission, mapped.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy));
        Assert.Null(mapped.Endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());
    }

    /// <summary>Violations of the N-06 catalogue rule (empty = compliant).</summary>
    private static List<string> CatalogueViolations(IEnumerable<string> endpointPolicies, IEnumerable<string> registered, HashSet<string> granted)
    {
        var registeredSet = registered.ToHashSet(StringComparer.Ordinal);
        var violations = endpointPolicies
            .Where(p => !registeredSet.Contains(p))
            .Select(p => $"endpoint policy '{p}' is not registered")
            .ToList();
        violations.AddRange(registeredSet.Where(p => !granted.Contains(p)).Select(p => $"permission '{p}' is held by no seeded role"));
        return violations;
    }

    /// <summary>Every public permission constant of Core, Connect and CRM (candidate registered permissions).</summary>
    private static IEnumerable<string> PermissionConstants() =>
        new[] { typeof(CorePermissions), typeof(ConnectPermissions), typeof(CrmPermissions) }
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);

    /// <summary>A minimal web host with the shared security and one probe endpoint requiring <paramref name="policy"/>.</summary>
    private WebApplication MinimalHost(string[] permissions, string policy)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration[AuthContract.AppConnectionStringKey] = _db.App();
        builder.Services.AddAliasWebSecurity("alias-crm", permissions);
        var app = builder.Build();
        app.UseAliasWebSecurity();
        app.MapGet(ProbePath, static () => Results.NoContent()).RequireAuthorization(policy);
        return app;
    }

    private static string FullMessage(Exception? exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
            if (current is AggregateException aggregate)
            {
                messages.AddRange(aggregate.InnerExceptions.Select(e => FullMessage(e)));
            }
        }

        return string.Join(" | ", messages);
    }
}
