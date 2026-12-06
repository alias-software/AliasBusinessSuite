namespace Alias.Connect.Runtime;

/// <summary>A request to run a sync now (M1: synchronous, on request; scheduling is PP-05).</summary>
/// <param name="CompanyId">The active company (from the company context, never from a request body).</param>
/// <param name="ConnectionId">A connection of that company.</param>
/// <param name="ObjectType">Business object, e.g. <c>customers</c>.</param>
/// <param name="TriggeredBy">User who started the run; null for system-triggered runs.</param>
public sealed record SyncRunRequest(Guid CompanyId, Guid ConnectionId, string ObjectType, Guid? TriggeredBy);

/// <summary>Typed outcome of <see cref="SyncRunner.RunAsync"/>; the HTTP mapping is T06b.</summary>
public abstract record SyncRunResult;

/// <summary>The run was started and has ended (<c>succeeded</c>, <c>partial</c>, <c>failed</c> or <c>interrupted</c>).</summary>
public sealed record SyncRunFinished(SyncRunSnapshot Run) : SyncRunResult;

/// <summary>Another run of the same (connection, object type) holds a valid lease (HTTP 409 in T06b).</summary>
public sealed record SyncRunAlreadyRunning(Guid ActiveRunId) : SyncRunResult;

/// <summary>No such connection in the request's company (HTTP 404 in T06b: no existence leak).</summary>
public sealed record SyncConnectionNotFound : SyncRunResult;

/// <summary>The connection exists but is disabled.</summary>
public sealed record SyncConnectionDisabled : SyncRunResult;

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
    string? ErrorSummary);
