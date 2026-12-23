using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Authorization outcomes as problem details instead of cookie redirects (ADR-0008): not authenticated → 401; authenticated
/// but not allowed → 403 and an audited denial (actor, active company if any, the missing permission).
/// </summary>
internal sealed class ProblemAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        if (authorizeResult.Challenged)
        {
            await Problems.WriteAsync(context, Problems.Unauthenticated()).ConfigureAwait(false);
            return;
        }

        if (authorizeResult.Forbidden)
        {
            if (context.GetEndpoint() is not null && context.User.FindUserId() is { } userId)
            {
                var missing = authorizeResult.AuthorizationFailure?.FailedRequirements.OfType<PermissionRequirement>().FirstOrDefault();
                var company = context.RequestServices.GetRequiredService<ICompanyContext>();
                using var auditTimeout = AuditTimeouts.ForDenial();
                await context.RequestServices.GetRequiredService<IAuditWriter>()
                    .AppendAsync(
                        new AuditEntry(
                            AuditActions.AuthorizationDenied,
                            AuditOutcomes.Denied,
                            userId,
                            context.User.Identity?.Name ?? AuditActors.Anonymous,
                            company.CompanyId,
                            ObjectType: "permission",
                            ObjectId: missing?.Permission),
                        auditTimeout.Token)
                    .ConfigureAwait(false);
            }

            await Problems.WriteAsync(context, Problems.Forbidden()).ConfigureAwait(false);
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult).ConfigureAwait(false);
    }
}
