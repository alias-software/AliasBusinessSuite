using System.Data.Common;
using Alias.Connect.Runtime.Persistence;

namespace Alias.Connect.Runtime;

/// <summary>A request to run a sync now (M1: synchronous, on request; scheduling is PP-05).</summary>
/// <param name="CompanyId">The active company (from the company context, never from a request body).</param>
/// <param name="ConnectionId">A connection of that company.</param>
/// <param name="ObjectType">Business object, e.g. <c>customers</c>.</param>
/// <param name="TriggeredBy">User who started the run; null for system-triggered runs.</param>
public sealed record SyncRunRequest(Guid CompanyId, Guid ConnectionId, string ObjectType, Guid? TriggeredBy)
{
    /// <summary>
    /// Id for the new run, chosen by a caller that must know it before the run starts (the start audit row); null = generated.
    /// </summary>
    public Guid? RunId { get; init; }

    /// <summary>
    /// Called once in the transaction that inserts the run row, before it commits and before any ERP call: the caller records
    /// who started the run (user audit row). The run and the record commit together; if this throws, no run starts, and a
    /// database timeout here is <see cref="SyncStartUnavailable"/>. Not called when the start is refused.
    /// </summary>
    public Func<DbTransaction, CancellationToken, Task>? RecordStart { get; init; }

    /// <summary>Why the caller's token stopped the run, for the run record (no secret, no personal data); null = a default text.</summary>
    public Func<string>? DescribeStop { get; init; }
}

/// <summary>Typed outcome of <see cref="SyncRunner.RunAsync"/>; the host maps it to HTTP.</summary>
public abstract record SyncRunResult;

/// <summary>The run was started and has ended (<c>succeeded</c>, <c>partial</c>, <c>failed</c> or <c>interrupted</c>).</summary>
public sealed record SyncRunFinished(SyncRunSnapshot Run) : SyncRunResult;

/// <summary>
/// The run was started and has stopped, but the database did not let its end be recorded or its record be read. The stored
/// status may still be <c>running</c>; the next start after the lease expires marks it interrupted.
/// </summary>
public sealed record SyncRunUnfinished(Guid RunId) : SyncRunResult;

/// <summary>Another run of the same (connection, object type) holds a valid lease (HTTP 409).</summary>
public sealed record SyncRunAlreadyRunning(Guid ActiveRunId) : SyncRunResult;

/// <summary>No such connection in the request's company (HTTP 404: no existence leak).</summary>
public sealed record SyncConnectionNotFound : SyncRunResult;

/// <summary>The connection exists but is disabled.</summary>
public sealed record SyncConnectionDisabled : SyncRunResult;

/// <summary>
/// The database did not let the run start in time (lock or statement timeout, or no free pooled connection). No run exists
/// and the ERP was not called; the caller may retry (HTTP 503).
/// </summary>
public sealed record SyncStartUnavailable : SyncRunResult;

/// <summary>The object type is not supported (M1: <c>customers</c> only).</summary>
public sealed record SyncObjectTypeNotSupported : SyncRunResult;

/// <summary>The persisted run record (<c>connect.sync_runs</c>); the error summary is already redacted.</summary>
public sealed record SyncRunSnapshot(
    Guid Id,
    Guid CompanyId,
    Guid ConnectionId,
    string ObjectType,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int RecordsRead,
    int RecordsCreated,
    int RecordsUpdated,
    int RecordsSkipped,
    int RecordsFailed,
    string? ErrorSummary)
{
    public static SyncRunSnapshot Of(SyncRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new SyncRunSnapshot(
            run.Id,
            run.CompanyId,
            run.ConnectionId,
            run.ObjectType,
            run.Status,
            run.StartedAt,
            run.FinishedAt,
            run.RecordsRead,
            run.RecordsCreated,
            run.RecordsUpdated,
            run.RecordsSkipped,
            run.RecordsFailed,
            run.ErrorSummary);
    }
}
