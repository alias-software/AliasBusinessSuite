using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>The policy names an endpoint may use: the permissions given to <c>AddAliasWebSecurity</c> and the session policy.</summary>
internal sealed class RegisteredPolicies
{
    public RegisteredPolicies(IEnumerable<string> permissions)
    {
        Names = permissions.Append(AliasSession.AuthenticatedPolicy).ToHashSet(StringComparer.Ordinal);
    }

    public IReadOnlySet<string> Names { get; }
}

/// <summary>
/// Refuses to start a host with an endpoint whose authorization metadata names an unregistered policy (T03 code review N-06).
/// ASP.NET Core would only notice on the first request to that endpoint, as a 500. Runs once the whole pipeline is built
/// (every endpoint is mapped) and before the server listens.
/// </summary>
internal sealed class EndpointPolicyCheck : IStartupFilter
{
    private readonly RegisteredPolicies _policies;

    public EndpointPolicyCheck(RegisteredPolicies policies)
    {
        _policies = policies;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        var unregistered = app.ApplicationServices.GetRequiredService<EndpointDataSource>().Endpoints
            .SelectMany(static endpoint => endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Select(data => (Endpoint: endpoint, data.Policy)))
            .Where(use => use.Policy is not null && !_policies.Names.Contains(use.Policy))
            .Select(static use => $"'{use.Policy}' ({use.Endpoint.DisplayName})")
            .ToList();
        if (unregistered.Count > 0)
        {
            throw new InvalidOperationException(
                "Endpoints require authorization policies that are not registered with AddAliasWebSecurity: "
                + string.Join(", ", unregistered) + ".");
        }
    };
}
