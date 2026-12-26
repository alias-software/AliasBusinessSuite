using System.Text.Json.Serialization;
using Alias.Connect.Abstractions;
using Alias.Connect.Runtime;
using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Alias.Crm.Host.Connect;

/// <summary>
/// Body of <c>POST /connect/sync-runs</c>. There is no company: it comes from the company context, and a <c>companyId</c>
/// member is ignored like any other unknown member.
/// </summary>
public sealed record StartSyncRunRequest(Guid? ConnectionId, [property: JsonPropertyName("object")] string? ObjectType);

/// <summary>What a run did with the records it read. <c>deadLettered</c> counts every rejected record.</summary>
public sealed record SyncRunCounters(int Read, int Created, int Updated, int Unchanged, int DeadLettered);

/// <summary>A sync run as the API returns it; the error summary is stored already redacted.</summary>
public sealed record SyncRunResponse(
    Guid Id,
    Guid ConnectionId,
    [property: JsonPropertyName("object")] string ObjectType,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    SyncRunCounters Counters,
    string? ErrorSummary);

/// <summary>An ERP connection as the API returns it: never its credential reference or settings.</summary>
public sealed record ConnectionItem(Guid Id, string DisplayName, string AdapterType, string AdapterProfile, bool IsEnabled);

/// <summary>A page of connections (ADR-0008 page/size pagination).</summary>
public sealed record ConnectionPage(IReadOnlyList<ConnectionItem> Items, int Page, int PageSize, int TotalCount);

/// <summary>Connect API (M1 §4, T06b): start and read a sync run, list the connections of the active company.</summary>
public static class ConnectEndpoints
{
    /// <summary>Idempotency operation of the start endpoint.</summary>
    public const string StartOperation = "connect.sync-runs.start";

    public const string StartedAction = "connect.sync_run.started";

    public const string AuditObjectType = "connect.sync_run";

    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    /// <summary>Under the host's <c>/api/v1</c> group.</summary>
    private const string RunsRoute = "/connect/sync-runs";

    private const string GetRunEndpointName = "getSyncRun";

    /// <summary>Time for each database step after the run: reading back a run stopped by its bound, and the audit row.</summary>
    private static readonly TimeSpan AfterRunTimeout = TimeSpan.FromSeconds(10);

    public static IEndpointRouteBuilder MapConnectEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost(RunsRoute, StartAsync)
            .RequireAuthorization(ConnectPermissions.SyncRun)
            .WithJsonBody<StartSyncRunRequest>()
            .WithIdempotentWrite(StartOperation)
            .WithName("startSyncRun")
            .WithTags("Connect")
            .Produces<SyncRunResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        api.MapGet(RunsRoute + "/{id:guid}", GetRunAsync)
            .RequireAuthorization(ConnectPermissions.SyncRun)
            .WithName(GetRunEndpointName)
            .WithTags("Connect")
            .Produces<SyncRunResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/connect/connections", ListConnectionsAsync)
            .RequireAuthorization(ConnectPermissions.SyncRun)
            .WithName("listConnections")
            .WithTags("Connect")
            .WithMetadata(
                new QueryParameterMetadata("page", true, "Page number, from 1.") { Minimum = 1, Default = 1 },
                new QueryParameterMetadata("pageSize", true, "Connections per page.") { Minimum = 1, Maximum = MaxPageSize, Default = DefaultPageSize })
            .Produces<ConnectionPage>();
        return api;
    }

    /// <summary>
    /// Runs a sync now and answers 201 with its record, whatever its final status. Two transactions are at work:
    /// <list type="bullet">
    /// <item>the request's (owned by <c>WithIdempotentWrite</c>) stays open for the whole run and holds the user's
    /// <see cref="StartedAction"/> audit row and the idempotency record. The audit row is written after the run: written
    /// before it, the open transaction would hold a lock on the audit table that the runner's own audit rows can end up
    /// waiting for. A refused start writes none;</item>
    /// <item>the runner commits the run and its pages on its own connection.</item>
    /// </list>
    /// Nothing here uses <c>RequestAborted</c>: a client that disconnects does not stop the run. The run ends at
    /// <see cref="SyncRunHostOptions.MaxDuration"/> or when the host stops.
    /// </summary>
    internal static async Task<IResult> StartAsync(
        HttpContext http,
        ICompanyContext company,
        SyncRunner runner,
        ConnectDbContext db,
        IAuditWriter audit,
        LinkGenerator links,
        IHostApplicationLifetime lifetime,
        IOptions<SyncRunHostOptions> options)
    {
        if (company.CompanyId is not { } companyId || http.User.FindUserId() is not { } userId)
        {
            return Problems.Forbidden();
        }

        var body = JsonRequestBody.Of<StartSyncRunRequest>(http);
        var errors = Validate(body);
        if (errors.Count > 0 || body.ConnectionId is not { } connectionId || body.ObjectType is not { } objectType)
        {
            return Problems.ValidationFailed(errors.ToArray());
        }

        var runId = Guid.CreateVersion7();
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        bounded.CancelAfter(options.Value.MaxDuration);
        SyncRunResponse run;
        try
        {
            var request = new SyncRunRequest(companyId, connectionId, objectType, userId) { RunId = runId };
            switch (await runner.RunAsync(request, bounded.Token).ConfigureAwait(false))
            {
                case SyncRunFinished finished:
                    run = ToResponse(finished.Run);
                    break;
                case SyncRunAlreadyRunning running:
                    return ConnectProblems.SyncAlreadyRunning(running.ActiveRunId);
                case SyncConnectionNotFound:
                    return Problems.NotFound();
                case SyncConnectionDisabled:
                    return ConnectProblems.ConnectionDisabled();
                case SyncStartUnavailable:
                    return ConnectProblems.SyncUnavailable(http);
                case SyncObjectTypeNotSupported:
                    return Problems.ValidationFailed(ObjectUnsupported());
                default:
                    throw new InvalidOperationException("Unknown sync run result.");
            }
        }
        catch (OperationCanceledException) when (bounded.IsCancellationRequested)
        {
            // The bound was reached. The runner has marked the run interrupted, unless it had not started one yet.
            using var readBack = new CancellationTokenSource(AfterRunTimeout);
            if (await FindRunAsync(db, companyId, runId, readBack.Token).ConfigureAwait(false) is not { } interrupted)
            {
                return ConnectProblems.SyncUnavailable(http);
            }

            run = interrupted;
        }

        // Own token: the bound may already be reached, and the run that exists must still be audited.
        using var auditing = new CancellationTokenSource(AfterRunTimeout);
        await audit.AppendAsync(
                new AuditEntry(
                    StartedAction,
                    AuditOutcomes.Success,
                    userId,
                    http.User.Identity?.Name ?? userId.ToString("D"),
                    companyId,
                    AuditObjectType,
                    run.Id.ToString("D")),
                auditing.Token)
            .ConfigureAwait(false);

        var location = links.GetPathByName(http, GetRunEndpointName, new RouteValueDictionary { { "id", run.Id } })
            ?? throw new InvalidOperationException("No route for " + GetRunEndpointName + ".");
        return TypedResults.Created(location, run);
    }

    /// <summary>One run of the active company; another company's id is the same 404 as an unknown one.</summary>
    internal static async Task<IResult> GetRunAsync(Guid id, HttpContext http, ICompanyContext company, ConnectDbContext db)
    {
        if (company.CompanyId is not { } companyId)
        {
            return Problems.Forbidden();
        }

        var run = await FindRunAsync(db, companyId, id, http.RequestAborted).ConfigureAwait(false);
        return run is null ? Problems.NotFound() : TypedResults.Ok(run);
    }

    /// <summary>The active company's connections, ordered by display name then id.</summary>
    internal static async Task<IResult> ListConnectionsAsync(HttpContext http, ICompanyContext company, ConnectDbContext db)
    {
        if (company.CompanyId is not { } companyId)
        {
            return Problems.Forbidden();
        }

        var cancellationToken = http.RequestAborted;
        var query = http.Request.Query;
        var errors = new List<ProblemFieldError>();
        if (!QueryValues.TryReadInt(query, "page", 1, out var page) || page < 1)
        {
            errors.Add(new ProblemFieldError("page", MessageKeys.ValidationPage));
        }

        if (!QueryValues.TryReadInt(query, "pageSize", DefaultPageSize, out var pageSize) || pageSize < 1 || pageSize > MaxPageSize)
        {
            errors.Add(new ProblemFieldError("pageSize", MessageKeys.ValidationPageSize));
        }

        if (errors.Count > 0)
        {
            return Problems.ValidationFailed(errors.ToArray());
        }

        var connections = db.Connections.AsNoTracking().Where(c => c.CompanyId == companyId);
        var totalCount = await connections.CountAsync(cancellationToken).ConfigureAwait(false);

        // 64-bit: a very large page number is just a page past the end, not an overflow.
        var offset = (page - 1L) * pageSize;
        var items = offset >= totalCount
            ? new List<ConnectionItem>()
            : await connections
                .OrderBy(c => c.DisplayName)
                .ThenBy(c => c.Id)
                .Skip((int)offset)
                .Take(pageSize)
                .Select(c => new ConnectionItem(c.Id, c.DisplayName, c.AdapterType, c.AdapterProfile, c.IsEnabled))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        return TypedResults.Ok(new ConnectionPage(items, page, pageSize, totalCount));
    }

    private static List<ProblemFieldError> Validate(StartSyncRunRequest body)
    {
        var errors = new List<ProblemFieldError>();
        if (body.ConnectionId is null)
        {
            errors.Add(new ProblemFieldError("connectionId", MessageKeys.ValidationRequired));
        }

        if (string.IsNullOrEmpty(body.ObjectType))
        {
            errors.Add(new ProblemFieldError("object", MessageKeys.ValidationRequired));
        }
        else if (!string.Equals(body.ObjectType, ConnectObjectTypes.Customers, StringComparison.Ordinal))
        {
            errors.Add(ObjectUnsupported());
        }

        return errors;
    }

    private static ProblemFieldError ObjectUnsupported() => new("object", ConnectMessageKeys.SyncObjectUnsupported);

    private static async Task<SyncRunResponse?> FindRunAsync(ConnectDbContext db, Guid companyId, Guid runId, CancellationToken cancellationToken)
    {
        var run = await db.SyncRuns.AsNoTracking()
            .SingleOrDefaultAsync(r => r.CompanyId == companyId && r.Id == runId, cancellationToken)
            .ConfigureAwait(false);
        return run is null ? null : ToResponse(SyncRunSnapshot.Of(run));
    }

    private static SyncRunResponse ToResponse(SyncRunSnapshot run) =>
        new(
            run.Id,
            run.ConnectionId,
            run.ObjectType,
            run.Status,
            run.StartedAt.ToUniversalTime(),
            run.FinishedAt?.ToUniversalTime(),
            new SyncRunCounters(run.RecordsRead, run.RecordsCreated, run.RecordsUpdated, run.RecordsSkipped, run.RecordsFailed),
            run.ErrorSummary);
}
