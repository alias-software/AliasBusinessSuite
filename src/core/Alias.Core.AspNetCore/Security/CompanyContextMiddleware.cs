using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Company context (ADR-0004): for an authenticated request carrying <see cref="AliasSession.CompanyHeaderName"/>, checks
/// in the database that the user is a member of that company and loads the user's permissions there (request-scoped, no
/// cross-request cache in M1). Malformed header → 400; not a member (existing or not) → 403 with the same body and an
/// audited denial written in its own transaction. Unauthenticated requests pass through untouched (the authorization
/// layer answers 401). Runs after authentication and before authorization.
/// </summary>
internal sealed class CompanyContextMiddleware
{
    private readonly RequestDelegate _next;

    public CompanyContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, CompanyContext company, CoreDbContext db, IAuditWriter audit)
    {
        var userId = context.User.FindUserId();
        if (userId is null || !context.Request.Headers.TryGetValue(AliasSession.CompanyHeaderName, out var values))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (values.Count != 1 || !Guid.TryParseExact(values[0], "D", out var companyId) || companyId == Guid.Empty)
        {
            await Problems.WriteAsync(context, Problems.MalformedCompanyHeader()).ConfigureAwait(false);
            return;
        }

        var cancellationToken = context.RequestAborted;
        var membershipId = await db.Memberships.AsNoTracking()
            .Where(m => m.UserId == userId.Value && m.CompanyId == companyId)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (membershipId is null)
        {
            using var auditTimeout = AuditTimeouts.ForDenial();
            await audit.AppendAsync(
                    new AuditEntry(
                        AuditActions.CompanyAccessDenied,
                        AuditOutcomes.Denied,
                        userId,
                        context.User.Identity?.Name ?? AuditActors.Anonymous,
                        companyId,
                        ObjectType: "company",
                        ObjectId: companyId.ToString("D")),
                    auditTimeout.Token)
                .ConfigureAwait(false);
            await Problems.WriteAsync(context, Problems.CompanyDenied()).ConfigureAwait(false);
            return;
        }

        var permissions = await (
                from grant in db.MembershipRoles.AsNoTracking()
                join permission in db.RolePermissions.AsNoTracking() on grant.RoleId equals permission.RoleId
                where grant.MembershipId == membershipId.Value && grant.CompanyId == companyId
                select permission.Permission)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        company.Activate(companyId, permissions);

        await _next(context).ConfigureAwait(false);
    }
}
