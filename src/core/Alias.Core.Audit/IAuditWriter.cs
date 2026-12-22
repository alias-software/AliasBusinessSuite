using System.Data.Common;

namespace Alias.Core.Audit;

/// <summary>
/// Minimal audit writer (M1 T03; T04 completes the audit service: redaction of <c>changes</c>, client IP rule D-12,
/// read API). Appends one row to <c>core.audit_events</c> (ADR-0006). The implementation persists only that row (it never
/// flushes the caller's pending changes, review H-01): when the caller has an open transaction the row commits or rolls
/// back with the change it describes; otherwise it is written in its own transaction (e.g. a denied request). The time is UTC from
/// the host clock; the correlation id is taken from the current request when not given.
/// The runtime role may only INSERT audit rows, so the writer never reads them back.
/// </summary>
public interface IAuditWriter
{
    Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// T04 stub (QA, tests first; signature from the T04 brief item 1, no behaviour): appends the row inside the given
    /// explicit transaction (used by Connect). The backend replaces this default member with the implementation.
    /// </summary>
    Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken) =>
        throw new NotImplementedException("T04: explicit-transaction audit append is not implemented yet.");

    /// <summary>
    /// T04 stub (QA, tests first; signature from the T04 brief item 1, no behaviour): appends a denial or failure row on its
    /// own connection and transaction (persists when the request's transaction rolls back), with the denial time budget
    /// and flood control. The backend replaces this default member with the implementation.
    /// </summary>
    Task AppendDenialAsync(AuditEntry entry) =>
        throw new NotImplementedException("T04: denial audit append is not implemented yet.");
}

/// <summary>What happened, who did it, in which company, on which object, with which outcome.</summary>
/// <param name="Action">Stable action name, e.g. <c>core.user.sessions_revoked</c> (see <see cref="AuditActions"/>).</param>
/// <param name="Outcome">One of <see cref="AuditOutcomes"/>.</param>
/// <param name="ActorId">User id; null for anonymous or system actors.</param>
/// <param name="ActorDisplay">User name, <c>anonymous</c> or <c>system:&lt;component&gt;</c>.</param>
/// <param name="CompanyId">Company the event belongs to; null only for tenant-level events (login, logout).</param>
/// <param name="Changes">
/// Field-level changes with their classification (T04 brief item 3; added test-first by QA, not yet serialised by the
/// writer). The service redacts and serialises them into the row's <c>changes</c> column.
/// </param>
public sealed record AuditEntry(
    string Action,
    string Outcome,
    Guid? ActorId,
    string ActorDisplay,
    Guid? CompanyId,
    string? ObjectType = null,
    string? ObjectId = null,
    string? CorrelationId = null,
    IReadOnlyList<AuditFieldChange>? Changes = null);

/// <summary>Audit action names written by Core (product modules declare their own).</summary>
public static class AuditActions
{
    public const string Login = "core.auth.login";

    public const string Logout = "core.auth.logout";

    public const string SessionsRevoked = "core.user.sessions_revoked";

    /// <summary>The <c>X-Alias-Company</c> header named a company the user is not a member of.</summary>
    public const string CompanyAccessDenied = "core.company.access_denied";

    /// <summary>An authenticated request lacked the permission required by the endpoint.</summary>
    public const string AuthorizationDenied = "core.authorization.denied";

    /// <summary>A state-changing request without a valid antiforgery token.</summary>
    public const string AntiforgeryRejected = "core.antiforgery.rejected";
}

/// <summary>Actor display names that are not user names.</summary>
public static class AuditActors
{
    public const string Anonymous = "anonymous";
}
