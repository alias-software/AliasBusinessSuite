using System.Data.Common;

namespace Alias.Core.Audit;

/// <summary>
/// The audit service (ADR-0006, T04 brief item 1): appends one row to <c>core.audit_events</c> per call. Contract shared by
/// every implementation:
/// <list type="bullet">
/// <item><b>Joins the caller's transaction.</b> <see cref="AppendAsync(AuditEntry, CancellationToken)"/> joins the
/// transaction open on the request's unit of work (<c>Alias.Core.Domain.IUnitOfWork</c>), so a success row commits or rolls
/// back with the change it describes; without an open transaction it writes in its own short transaction.
/// <see cref="AppendAsync(AuditEntry, DbTransaction, CancellationToken)"/> joins the given explicit transaction (Connect).</item>
/// <item><b>Never flushes unrelated changes</b> (review H-01): only its own row is written, through a short-lived context
/// on the same connection; pending tracked changes of the caller's contexts are neither saved nor discarded.</item>
/// <item><b>Denials and failures</b> go through <see cref="AppendDenialAsync"/>: its own connection and transaction (the
/// row persists when the request's transaction rolls back), its own time budget (not the request's abort token), and
/// denial flood control (at most N rows per key and window, then one <c>core.audit.denials_throttled</c> row).</item>
/// <item>Plain INSERT, never read back (the runtime role has INSERT only). Time = UTC from the host clock; correlation id
/// = the W3C trace id of the current activity unless given; client IP filled by the service (truncated, never from the
/// caller; null for <c>system:*</c> actors); <see cref="AuditEntry.Changes"/> redacted and serialised by the service
/// (<c>Secret</c> and secret-looking names → <c>"[redacted]"</c>, <c>Personal</c> → <c>{ "changed": true }</c>, 8 KB cap).</item>
/// </list>
/// </summary>
public interface IAuditWriter
{
    /// <summary>Appends a row in the request's unit-of-work transaction, or in its own short transaction when none is open.</summary>
    Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// Appends a row inside the given explicit transaction (and on its connection): it commits or rolls back with it. Used
    /// by components that own their transaction (Connect sync runs).
    /// </summary>
    Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Appends a denial or failure row (outcome <c>denied</c> or <c>failed</c>; a success outcome is refused) on its own
    /// connection and transaction, so it persists when the request's transaction rolls back. Uses the denial time budget,
    /// not the request's abort token, and passes through denial flood control: a suppressed row is not an error.
    /// </summary>
    Task AppendDenialAsync(AuditEntry entry);

    /// <summary>
    /// <see cref="AppendDenialAsync(AuditEntry)"/> whose flood-control key also carries a keyed hash (per-process HMAC) of
    /// <paramref name="floodSubject"/>, e.g. the normalised user name submitted to a failed login, whether or not an account
    /// has that name (security scan, round 2: known and unknown names must get identical decisions). The subject is never
    /// stored, logged or hashed into the row.
    /// </summary>
    Task AppendDenialAsync(AuditEntry entry, string floodSubject);
}

/// <summary>What happened, who did it, in which company, on which object, with which outcome.</summary>
/// <param name="Action">Stable action name, e.g. <c>core.user.sessions_revoked</c> (see <see cref="AuditActions"/>).</param>
/// <param name="Outcome">One of <see cref="AuditOutcomes"/>.</param>
/// <param name="ActorId">User id; null for anonymous or system actors.</param>
/// <param name="ActorDisplay">User name, <c>anonymous</c> or <c>system:&lt;component&gt;</c>.</param>
/// <param name="CompanyId">Company the event belongs to; null only for tenant-level events (login, logout).</param>
/// <param name="ObjectType">Kind of object acted on (e.g. <c>user</c>, <c>crm.account</c>).</param>
/// <param name="ObjectId">Identifier of the object (at most 100 characters are stored).</param>
/// <param name="CorrelationId">Correlation id; the W3C trace id of the current activity when null.</param>
/// <param name="Changes">
/// Field-level changes with their classification. The service redacts and serialises them into the row's <c>changes</c>
/// column (null or empty → SQL NULL).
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
