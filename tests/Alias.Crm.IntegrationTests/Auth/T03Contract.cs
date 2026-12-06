namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// T03 contract: the HTTP/configuration surface the T03 acceptance tests rely on (written test-first by QA, M1 §4,
/// ADR-0004/0005/0006/0008). The backend implements exactly this; any change is agreed with QA and updated here.
/// <list type="bullet">
/// <item><b>Configuration:</b> the host reads the runtime connection (role <c>alias_app</c>) from
/// <c>ConnectionStrings:AliasApp</c> (same name as the seeder). Tests pass it with <c>UseSetting</c> (host setting).</item>
/// <item><b>Errors:</b> 400/401/403/404 responses are RFC 9457 problem details (<c>application/problem+json</c>), never
/// redirects (no <c>/Account/Login</c> 302) and never stack traces.</item>
/// <item><b>Login:</b> <c>POST /api/v1/auth/login</c> body <c>{ "userName": "...", "password": "..." }</c>; success
/// 200 or 204 and sets the session cookie; every failure (unknown user, wrong password, locked out, disabled) is the
/// same 401 problem (only <c>traceId</c>/<c>correlationId</c>/<c>instance</c> may differ). Anonymous and exempt from
/// antiforgery (no session exists yet to bind a token to; protected by rate limits and lockout). Rate limits: the tests
/// give every client its own remote IP and one account sees at most 6 attempts in a test, so the per-account limit must
/// allow at least 6 attempts in quick succession (AT-M1-01 asserts lockout, not 429).</item>
/// <item><b>Session cookie:</b> every cookie set by the API is <c>HttpOnly; Secure; SameSite=Strict</c>; the default
/// authenticate scheme is a cookie scheme with <c>ExpireTimeSpan</c> 8 h and <c>SlidingExpiration</c>; absolute
/// lifetime 12 h from login, computed with the DI <see cref="TimeProvider"/> (tests replace it).</item>
/// <item><b>Logout:</b> <c>POST /api/v1/auth/logout</c> (authenticated, antiforgery) → 204; invalidates server-side
/// (security stamp), so a copy of the old cookie is rejected (401).</item>
/// <item><b>Me:</b> <c>GET /api/v1/auth/me</c> → 200
/// <c>{ "user": { "id", "userName", "displayName" }, "memberships": [ { "companyId", "companyName", "roles": [..],
/// "permissions": [..] } ] }</c>, loaded from the database on every request.</item>
/// <item><b>Antiforgery:</b> <c>GET /api/v1/auth/antiforgery</c> (authenticated) → 200
/// <c>{ "requestToken": "...", "headerName": "X-XSRF-TOKEN" }</c> and sets the antiforgery cookie. Every
/// POST/PUT/PATCH/DELETE except login requires header <see cref="AntiforgeryHeader"/>; a missing, invalid or
/// foreign-session token → 400 problem, no state change, no success audit. Unauthenticated requests get 401 before
/// antiforgery is evaluated.</item>
/// <item><b>Revoke sessions:</b> <c>POST /api/v1/core/users/{id}/revoke-sessions</c> (no body), policy
/// <c>core.users.manage</c> in the active company → 204 (a repeat is 204 too). The target must be a member of the
/// active company, otherwise 404 (no existence leak; same as an unknown id). Writes one audit event: action
/// <see cref="RevokeSessionsAuditAction"/>, outcome <c>success</c>, actor = caller, company = active company,
/// <c>object_id</c> = target user id (Guid "D" format).</item>
/// <item><b>Company context:</b> header <see cref="CompanyHeader"/> (Guid). When present it is validated against the
/// user's current memberships on <i>every</i> authenticated request (including <c>/auth/me</c>): not a member (existing
/// or non-existent company) → 403 problem + one audit row (outcome <c>denied</c>, actor_id = user, company_id =
/// requested id), written in its own transaction. Malformed value → 400. A permission-protected endpoint without the
/// header → 403 (no active company, no permissions). Permissions are those of the active company only.</item>
/// <item><b>Session revalidation (every request):</b> security stamp checked with interval 0; in addition a disabled
/// user (<c>core.users.is_disabled</c>, even if the stamp did not change) or a user without any membership is rejected
/// with 401. A password change through <c>UserManager&lt;AliasUser&gt;</c> (registered in the host DI) updates the
/// stamp.</item>
/// <item><b>Authorization:</b> policy name = permission name (<c>crm.accounts.read</c>, <c>crm.accounts.create</c>,
/// <c>connect.sync.run</c>, <c>core.audit.read</c>, <c>core.users.manage</c>); the fallback policy is set and denies
/// anonymous users; under <c>/api/v1</c> only <see cref="AnonymousAllowList"/> carries <c>AllowAnonymous</c>.</item>
/// <item><b>Data Protection:</b> key ring persisted only in <c>core.data_protection_keys</c>; fixed application name
/// (<c>DataProtectionOptions.ApplicationDiscriminator</c> set, not derived from the content root).</item>
/// <item><b>Host-startup safety (AT-M1-18, T02 follow-up):</b> the checks run while the host starts (an
/// <c>IHostedService</c>/<c>IHostedLifecycleService</c> registered in DI, so <c>WebApplicationFactory</c> runs them too;
/// code placed after <c>app.Build()</c> in Program.cs does not run under the factory). On a violation the start throws;
/// the exception message chain names <b>every</b> violated condition with the tokens used in
/// <see cref="HostStartupSafetyTests"/>; the process exits non-zero and logs the reason without the connection string
/// or password.</item>
/// </list>
/// </summary>
internal static class T03Contract
{
    public const string Login = "/api/v1/auth/login";

    public const string Logout = "/api/v1/auth/logout";

    public const string Me = "/api/v1/auth/me";

    public const string Antiforgery = "/api/v1/auth/antiforgery";

    public const string RevokeSessionsTemplate = "/api/v1/core/users/{id}/revoke-sessions";

    public const string AntiforgeryHeader = "X-XSRF-TOKEN";

    public const string CompanyHeader = "X-Alias-Company";

    public const string ProblemJson = "application/problem+json";

    public const string AppConnectionStringKey = "ConnectionStrings:AliasApp";

    public const string RevokeSessionsAuditAction = "core.user.sessions_revoked";

    public const string UsersManagePolicy = "core.users.manage";

    /// <summary>"METHOD /route" of the only anonymous endpoints under <c>/api/v1</c>.</summary>
    public static IReadOnlyList<string> AnonymousAllowList { get; } = new[] { "POST " + Login };

    /// <summary>Endpoints T03 must map (so that AT-M1-02 cannot pass vacuously).</summary>
    public static IReadOnlyList<string> T03Endpoints { get; } = new[]
    {
        "POST " + Login,
        "POST " + Logout,
        "GET " + Me,
        "GET " + Antiforgery,
        "POST " + RevokeSessionsTemplate,
    };

    public static string RevokeSessions(Guid userId) => $"/api/v1/core/users/{userId:D}/revoke-sessions";
}
