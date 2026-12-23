using System.Security.Claims;

namespace Alias.Core.Identity;

/// <summary>
/// Claims carried by the ALIAS session cookie (ADR-0005). Only identity and session facts: never a company, a role or a
/// permission (those are loaded from the database on every request).
/// </summary>
public static class AliasClaimTypes
{
    /// <summary>User id (<see cref="AliasUser"/> key, Guid "D" format). Also the antiforgery binding.</summary>
    public const string UserId = ClaimTypes.NameIdentifier;

    /// <summary>User name at login time (display in audit only, never used for authorization).</summary>
    public const string UserName = ClaimTypes.Name;

    /// <summary>Security stamp at login time; the session is rejected as soon as the stored stamp differs.</summary>
    public const string SecurityStamp = "alias:security_stamp";

    /// <summary>Login time (Unix seconds, UTC): start of the 12 h absolute session lifetime.</summary>
    public const string LoginAt = "alias:login_at";

    /// <summary>The user id of an authenticated principal, or null.</summary>
    public static Guid? FindUserId(this ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return principal.Identity?.IsAuthenticated == true
            && Guid.TryParseExact(principal.FindFirstValue(UserId), "D", out var id)
                ? id
                : null;
    }
}
