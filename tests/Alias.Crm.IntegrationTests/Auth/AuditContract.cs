namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// T04 contract: what the T04 acceptance tests rely on (written test-first by QA from the T04 brief, ADR-0004 §3,
/// ADR-0006, ADR-0008 and the T03 review follow-ups). The backend implements exactly this; any change is agreed with QA and
/// written here. Message keys are dotted snake_case (lead decision D-34), so the brief's <c>validation.pageSize</c> is
/// <c>validation.page_size</c> here.
/// <list type="bullet">
/// <item><b>Audit writer</b> (<c>IAuditWriter</c>, scoped): <c>AppendAsync(entry, ct)</c> joins the transaction open on the
/// request's <c>IUnitOfWork</c> and otherwise writes in its own short transaction; <c>AppendAsync(entry, transaction,
/// ct)</c> joins the given explicit transaction; <c>AppendDenialAsync(entry)</c> always writes on its own connection and
/// transaction (survives a rollback of the request's transaction) and passes through flood control. No append ever saves
/// another pending tracked change (H-01). Time = DI <see cref="TimeProvider"/> (UTC); correlation id = W3C trace id
/// (32 lowercase hex, the request's <c>traceparent</c> trace id when one is sent).</item>
/// <item><b>Unit of work</b> (<c>Alias.Core.Domain.IUnitOfWork</c>, scoped): <c>CoreDbContext</c>, <c>CrmDbContext</c> and
/// <c>ConnectDbContext</c> are registered in the host and, resolved in one DI scope, return the <b>same</b>
/// <c>DbConnection</c> instance from <c>Database.GetDbConnection()</c>. The host registers its single
/// <c>Npgsql.NpgsqlDataSource</c> as a singleton service (the tests drain its pool to check <c>SET LOCAL</c> scoping).</item>
/// <item><b>Changes</b> (column <c>changes</c>, jsonb): <c>{ "&lt;field&gt;": { "before": v, "after": v } }</c>;
/// <c>Secret</c> → both values <see cref="Redacted"/>; <c>Personal</c> → exactly <c>{ "changed": true }</c> (no values);
/// a field whose name contains (case-insensitive) one of <see cref="SafetyNetKeywords"/> is redacted like a secret whatever
/// its classification; no changes → SQL NULL. Above <see cref="MaxChangesBytes"/> (UTF-8 size of the stored JSON) every
/// value is dropped, every field name is kept somewhere in the JSON, and the top-level object has <c>"truncated": true</c>
/// (the tests accept any such shape and require the stored text to stay within the cap).</item>
/// <item><b>Client IP</b> (column <c>client_ip</c>): read only from <c>IHttpContextAccessor.HttpContext.Connection
/// .RemoteIpAddress</c> (never <c>X-Forwarded-For</c> unless forwarded headers are configured — not in tests); IPv4 keeps
/// /24 written <c>a.b.c.0</c>; IPv6 keeps /48 written as <see cref="System.Net.IPAddress.ToString"/> of the masked address
/// (e.g. <c>2001:db8:abcd::</c>); an IPv4-mapped IPv6 address is treated as IPv4; actor <see cref="SystemConnectActor"/>
/// → NULL. No client IP (no HTTP context) → NULL.</item>
/// <item><b>Company guard</b>: a SaveChanges interceptor on every host-resolved context. <c>Alias.Core.Companies.ICompanyScope</c>
/// is a scoped service; in a DI scope it reports that scope's <c>ICompanyContext.CompanyId</c> (also outside HTTP, e.g.
/// after <c>CompanyContext.Activate</c> in a test scope). Rejections throw
/// <c>Alias.Core.Companies.CompanyScopeViolationException</c> from <c>SaveChanges</c> before any command is sent; this
/// includes a modified <c>CompanyId</c> on a tracked entity (the guard must see it before EF's own key check). The HTTP
/// answer is <see cref="AuthContract.Problems.NotFound"/> plus one denial row <see cref="ScopeViolationAction"/> (actor =
/// user, company = active company). Query filters: no scope → no rows; scope A → A's rows only, on every
/// <c>ICompanyOwned</c> entity except <see cref="QueryFilterAllowList"/>.</item>
/// <item><b>Audit read API</b> <see cref="AuditEvents"/>: policy <see cref="AuditReadPermission"/> in the active company
/// (otherwise 403 <see cref="AuthContract.Problems.Forbidden"/> + one <c>core.authorization.denied</c> row with
/// <c>object_id</c> = the missing permission); query <c>objectId</c> (optional, ≤ <see cref="ObjectIdMax"/> chars),
/// <c>page</c> (≥ 1, default 1), <c>pageSize</c> (<see cref="PageSizeMin"/>–<see cref="PageSizeMax"/>; default
/// <see cref="DefaultPageSize"/>, echoed). Response 200 <c>{ items, page, pageSize, totalCount }</c>, each item exactly
/// <see cref="AuditItemFields"/> (no <c>clientIp</c>, no <c>companyId</c>), <c>changes</c> a JSON object or null, order
/// <c>occurred_at desc, id desc</c>; only the active company's events (no tenant-level events in M1). Each read writes one
/// <see cref="AuditReadAction"/> success row (actor, company, <c>object_id</c> = the <c>objectId</c> filter or NULL). The
/// company is set with <c>set_config('app.company_id', …, true)</c> inside a transaction: no pooled connection keeps it.</item>
/// <item><b>Denial flood control</b> (S-05): key (action, actor id — or for anonymous actors the truncated client IP —,
/// company id — only when it is the request's validated active company, never an id the caller is not a member of); at most <see cref="DenialPermitLimit"/> denial rows per key per <see cref="DenialWindow"/>; the first
/// suppressed denial of a window writes one <see cref="DenialsThrottledAction"/> row (outcome <c>denied</c>, same actor id
/// and company as the suppressed denial, <c>changes</c> = <c>{ "action": "&lt;suppressed action&gt;" }</c>); later ones
/// in the window write nothing. Responses are unchanged. When <see cref="Settings.MaxPartitions"/> keys exist, further keys
/// share one limiter per action with the same limit and window. Success rows are never throttled. Configuration keys:
/// <see cref="Settings"/>.</item>
/// <item><b>T03 follow-ups</b>: R3-1 the host refuses to start when <c>alias_app</c> has <c>SET</c> or <c>ALTER SYSTEM</c>
/// on parameter <c>session_replication_role</c> (message names the parameter); R3-2 a login body with invalid UTF-8 or an
/// unpaired surrogate escape inside a string → <see cref="AuthContract.Problems.LoginInvalid"/>; R3-3
/// <c>LoginRequest.ToString()</c> never contains the password; N-2 a chunked login body of exactly 8192 bytes is read as a
/// body, 8193 bytes → <see cref="AuthContract.Problems.LoginInvalid"/>.</item>
/// </list>
/// </summary>
internal static class AuditContract
{
    public const string AuditEvents = "/api/v1/core/audit-events";

    public const string AuditReadPermission = "core.audit.read";

    /// <summary>Endpoints T04 must map (AT-M1-02 also covers them through the "every endpoint" tests once mapped).</summary>
    public static IReadOnlyList<string> Endpoints { get; } = new[] { "GET " + AuditEvents };

    public const string AuditReadAction = "core.audit.read";

    public const string DenialsThrottledAction = "core.audit.denials_throttled";

    public const string ScopeViolationAction = "core.company.scope_violation";

    /// <summary>T03 denial action of a missing permission (403), moved to <c>AppendDenialAsync</c> in T04.</summary>
    public const string AuthorizationDeniedAction = "core.authorization.denied";

    public const string LoginAction = "core.auth.login";

    public const string SystemConnectActor = "system:connect";

    public const string Redacted = "[redacted]";

    public const int MaxChangesBytes = 8 * 1024;

    public const int PageSizeMin = 1;

    public const int PageSizeMax = 100;

    /// <summary>
    /// Page size when <c>pageSize</c> is absent (ADR-0008 sets only the maximum; lead decision on QA's open point 7, pinned
    /// by the backend in T04).
    /// </summary>
    public const int DefaultPageSize = 50;

    public const int ObjectIdMax = 100;

    public const int DenialPermitLimit = 10;

    public static readonly TimeSpan DenialWindow = TimeSpan.FromSeconds(60);

    public const int DefaultMaxPartitions = 10_000;

    /// <summary>Field-name fragments redacted whatever the classification (case-insensitive "contains").</summary>
    public static IReadOnlyList<string> SafetyNetKeywords { get; } =
        new[] { "password", "secret", "token", "credential", "apikey", "api_key", "connectionstring" };

    /// <summary>The only <c>ICompanyOwned</c> entities without a read query filter in M1 (brief item 6, open question 4).</summary>
    public static IReadOnlyList<string> QueryFilterAllowList { get; } =
        new[] { "Alias.Core.Identity.Membership", "Alias.Core.Identity.MembershipRole" };

    /// <summary>Exactly the properties of one audit item in the API response.</summary>
    public static IReadOnlyList<string> AuditItemFields { get; } = new[]
    {
        "id", "occurredAt", "actorId", "actorDisplay", "action", "objectType", "objectId", "outcome", "correlationId", "changes",
    };

    /// <summary>Host configuration keys of denial flood control (defaults in brackets).</summary>
    public static class Settings
    {
        /// <summary>Denial rows per key per window [10].</summary>
        public const string PermitLimit = "Alias:Audit:DenialFloodControl:PermitLimit";

        /// <summary>Fixed window, a <see cref="TimeSpan"/> string [00:01:00].</summary>
        public const string Window = "Alias:Audit:DenialFloodControl:Window";

        /// <summary>Maximum number of per-key partitions before the per-action overflow limiter applies [10000].</summary>
        public const string MaxPartitions = "Alias:Audit:DenialFloodControl:MaxPartitions";

        /// <summary>
        /// Partitions one actor may hold across companies before its further keys share one limiter per action [16]
        /// (security hardening of S-05, lead instruction).
        /// </summary>
        public const string MaxPartitionsPerActor = "Alias:Audit:DenialFloodControl:MaxPartitionsPerActor";
    }

    /// <summary>Problem types added by T04 (same shape as <see cref="AuthContract.Problems"/>).</summary>
    public static class Problems
    {
        /// <summary>400 <c>pageSize</c> below 1 or above 100 (a non-numeric value is a 400 problem too; its type is not pinned).</summary>
        public static readonly AuthContract.ProblemType PageSizeInvalid = new(400, "validation-failed", "validation.page_size");

        /// <summary>400 <c>page</c> below 1.</summary>
        public static readonly AuthContract.ProblemType PageInvalid = new(400, "validation-failed", "validation.page");

        /// <summary>400 <c>objectId</c> longer than 100 characters.</summary>
        public static readonly AuthContract.ProblemType ObjectIdInvalid = new(400, "validation-failed", "validation.object_id");
    }
}
