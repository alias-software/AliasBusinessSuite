namespace Alias.Core.AspNetCore.Security;

/// <summary>Session, antiforgery and company-context constants of every ALIAS product host (ADR-0004, ADR-0005).</summary>
public static class AliasSession
{
    /// <summary>The cookie authentication scheme (default scheme of the host).</summary>
    public const string Scheme = "Alias.Session";

    /// <summary><c>__Host-</c> prefix: the browser accepts it only with <c>Secure</c>, <c>Path=/</c> and no <c>Domain</c>.</summary>
    public const string CookieName = "__Host-alias.session";

    public const string AntiforgeryCookieName = "__Host-alias.af";

    /// <summary>Header carrying the antiforgery request token on state-changing requests.</summary>
    public const string AntiforgeryHeaderName = "X-XSRF-TOKEN";

    /// <summary>Header naming the active company (Guid "D" format), validated against memberships on every request.</summary>
    public const string CompanyHeaderName = "X-Alias-Company";

    /// <summary>Authorization policy of endpoints that need a session but no permission (logout, me, antiforgery).</summary>
    public const string AuthenticatedPolicy = "alias.authenticated";

    /// <summary>Per-IP rate-limit policy of the login endpoint (the per-account limit is applied in the handler).</summary>
    public const string LoginRateLimitPolicy = "alias.login";

    /// <summary>Sliding expiration: the session ends after 8 h without a request.</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(8);

    /// <summary>Absolute lifetime: the session ends 12 h after login whatever the activity.</summary>
    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromHours(12);
}
