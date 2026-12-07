namespace Alias.Core.Identity;

/// <summary>
/// The active company of the current request and the caller's permissions in it (ADR-0004, ADR-0005). Set once per
/// request from the <c>X-Alias-Company</c> header after checking the user's membership in the database; never from the
/// cookie or the request body. Without a validated header there is no active company and no permission.
/// </summary>
public interface ICompanyContext
{
    /// <summary>The validated active company, or null.</summary>
    Guid? CompanyId { get; }

    /// <summary>Permissions granted by the user's roles in <see cref="CompanyId"/> (empty without an active company).</summary>
    IReadOnlySet<string> Permissions { get; }

    bool HasPermission(string permission);
}
