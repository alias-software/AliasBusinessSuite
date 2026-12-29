using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Who acts, and in which company: what an application service needs from a request, without HTTP. Both come from the verified
/// session and company context, never from the body.
/// </summary>
public sealed record CompanyActor(Guid CompanyId, Guid UserId, string Display)
{
    /// <summary>Prints the ids only: the user name is personal data.</summary>
    public override string ToString() => $"CompanyActor {{ CompanyId = {CompanyId}, UserId = {UserId} }}";

    /// <summary>A success row of the audit trail for this actor.</summary>
    public AuditEntry Success(string action, string objectType, Guid objectId, IReadOnlyDictionary<string, AuditFieldChange>? changes = null) =>
        new(action, AuditOutcomes.Success, UserId, Display, CompanyId, objectType, objectId.ToString("D"), Changes: changes);
}

/// <summary>Reads the <see cref="CompanyActor"/> of a request.</summary>
public static class CompanyActorExtensions
{
    /// <summary>Null when the request has no active company or no user; the endpoint then answers 403.</summary>
    public static CompanyActor? FindCompanyActor(this HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.RequestServices.GetRequiredService<ICompanyContext>().CompanyId is { } companyId && http.User.FindUserId() is { } userId
            ? new CompanyActor(companyId, userId, http.User.Identity?.Name ?? userId.ToString("D"))
            : null;
    }
}
