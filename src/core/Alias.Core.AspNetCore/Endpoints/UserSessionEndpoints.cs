using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Endpoints;

/// <summary>User session administration (ADR-0005): <c>POST core/users/{id}/revoke-sessions</c>.</summary>
public static class UserSessionEndpoints
{
    public static IEndpointRouteBuilder MapAliasUserSessionEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/core/users/{id:guid}/revoke-sessions", RevokeSessionsAsync)
            .RequireAuthorization(CorePermissions.UsersManage)
            .WithAuditAction(AuditActions.SessionsRevoked)
            .WithName("revokeUserSessions")
            .WithTags("Users")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    /// <summary>
    /// Changes the target's security stamp, so every existing session of that user is rejected on its next request; the
    /// stamp update and the audit event commit in one transaction. The target must be a member of the active company,
    /// otherwise 404 exactly like an unknown id (audited as a denial). Repeating it is accepted (204).
    /// </summary>
    internal static async Task<IResult> RevokeSessionsAsync(
        Guid id,
        HttpContext http,
        ICompanyContext company,
        CoreDbContext db,
        UserManager<AliasUser> users,
        IUnitOfWork unitOfWork,
        IAuditWriter audit)
    {
        var cancellationToken = http.RequestAborted;
        if (company.CompanyId is not { } companyId || http.User.FindUserId() is not { } actorId)
        {
            return Problems.Forbidden();
        }

        var actor = http.User.Identity?.Name ?? actorId.ToString("D");
        var target = id.ToString("D");
        var isMember = await db.Memberships.AsNoTracking()
            .AnyAsync(m => m.CompanyId == companyId && m.UserId == id, cancellationToken)
            .ConfigureAwait(false);
        var user = isMember ? await users.FindByIdAsync(target).ConfigureAwait(false) : null;
        if (user is null)
        {
            await audit.AppendDenialAsync(
                    new AuditEntry(AuditActions.SessionsRevoked, AuditOutcomes.Denied, actorId, actor, companyId, "user", target))
                .ConfigureAwait(false);
            return Problems.NotFound();
        }

        // Stamp update and audit row in one unit of work (an exception rolls it back when the scope ends).
        await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        AuthEndpoints.EnsureSucceeded(
            await IdentityUpdates.WithRetryAsync(db, user, users.UpdateSecurityStampAsync, cancellationToken).ConfigureAwait(false));
        await audit.AppendAsync(
                new AuditEntry(AuditActions.SessionsRevoked, AuditOutcomes.Success, actorId, actor, companyId, "user", target),
                cancellationToken)
            .ConfigureAwait(false);
        await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
