using Alias.Core.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>The caller must hold <see cref="Permission"/> in the request's validated active company.</summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        Permission = permission;
    }

    public string Permission { get; }
}

/// <summary>
/// Succeeds only for an authenticated user whose <see cref="ICompanyContext"/> (loaded from the database for this request)
/// contains the permission. No active company (no or invalid header) → no permission.
/// </summary>
internal sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (context.Resource is HttpContext http
            && http.User.FindUserId() is not null
            && http.RequestServices.GetRequiredService<ICompanyContext>().HasPermission(requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Policy registration (ADR-0005): one policy per permission, named after it; deny-by-default fallback.</summary>
internal static class PermissionPolicies
{
    public static void Configure(AuthorizationOptions options, IEnumerable<string> permissions)
    {
        options.AddPolicy(AliasSession.AuthenticatedPolicy, policy => policy.RequireAuthenticatedUser());
        foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
        {
            options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(permission)));
        }

        // Fallback (endpoints without any authorization metadata): authenticated AND an explicit permission, which such an
        // endpoint cannot declare, so it is denied to everyone. Anonymous endpoints must opt out explicitly.
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(static _ => false)
            .Build();
    }
}
