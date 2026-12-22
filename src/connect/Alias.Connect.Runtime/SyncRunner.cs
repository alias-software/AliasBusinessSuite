using System.Data;
using System.Text.Json;
using Alias.Connect.Abstractions;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;
using Alias.Connect.Runtime.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Alias.Connect.Runtime;

/// <summary>
/// Runs one customer sync for a connection (ADR-0007 [M1]), synchronously:
/// <list type="bullet">
/// <item><b>Start</b> — lease-protected: an expired <c>running</c> run is marked <c>interrupted</c>; if another run still
/// holds its lease the result is <see cref="SyncRunAlreadyRunning"/>; the partial unique index
/// <c>ux_sync_runs_one_running_per_connection_object</c> settles concurrent starts.</item>
/// <item><b>Pages</b> — read from the stored watermark (inclusive, overlap) in (change timestamp, external id) order;
/// every adapter call has a timeout and bounded retries (<see cref="ErpCallPolicy"/>). Each page is applied in <b>one
/// transaction</b>: lease check (fencing), account upserts through the CRM port (which audits), external links, dead
/// letters, run counters and the watermark advance commit together, or not at all.</item>
/// <item><b>Records</b> — a record the CRM rejects, or one carrying the credential, goes to <c>connect.dead_letters</c>
/// (connection and run from this run, T02 review F-6) inside the page transaction, so the watermark may pass it. So do
/// records with control characters, too many fields or a change timestamp beyond now + the tolerance; the watermark
/// never moves past now + the tolerance. Dead-letter payloads are size-bounded.</item>
/// <item><b>Limits</b> — a run stops at a page boundary after its record or duration limit, once its watermark has
/// moved past the starting timestamp; the next run continues.</item>
/// <item><b>End</b> — <c>succeeded</c>, <c>partial</c> (dead letters), <c>failed</c> (redacted error summary) or, when
/// the lease was lost to a newer start, <c>interrupted</c> without further writes.</item>
/// </list>
/// The credential is resolved per run from the connection's reference and removed from every log entry, run record,
/// error and dead letter.
/// </summary>
public sealed class SyncRunner
{
    /// <summary>Minimum length of a resolved credential (review L-3).</summary>
    public const int MinimumCredentialLength = 8;

    private const int ErrorSummaryMaxLength = 2000;
    private const int ExternalIdMaxLength = 200;
    private const int PayloadValueMaxLength = 1000;
    private const string RecordSavepoint = "alias_connect_record";

    private static readonly Action<ILogger, Guid, Guid, string, Exception?> LogRunStarted = LoggerMessage.Define<Guid, Guid, string>(
        LogLevel.Information, new EventId(6001, "ConnectRunStarted"), "Sync run {RunId} started for connection {ConnectionId} ({ObjectType}).");

    private static readonly Action<ILogger, Guid, Guid, int, Exception?> LogInterruptedPrevious = LoggerMessage.Define<Guid, Guid, int>(
        LogLevel.Warning,
        new EventId(6002, "ConnectRunInterruptedPrevious"),
        "Sync run {RunId} started after marking runs of connection {ConnectionId} interrupted (lease expired): {Count}.");

    private static readonly Action<ILogger, Guid, int, int, int, int, int, Exception?> LogPageCommitted =
        LoggerMessage.Define<Guid, int, int, int, int, int>(
            LogLevel.Information,
            new EventId(6003, "ConnectPageCommitted"),
            "Sync run {RunId} committed a page: read {Read}, created {Created}, updated {Updated}, unchanged {Unchanged}, failed {Failed}.");

    private static readonly Action<ILogger, Guid, int, string, long, Exception?> LogCallRetry = LoggerMessage.Define<Guid, int, string, long>(
        LogLevel.Warning,
        new EventId(6004, "ConnectCallRetry"),
        "Sync run {RunId}: ERP call attempt {Attempt} failed ({Error}); retrying in {DelayMs} ms.");

    private static readonly Action<ILogger, Guid, string, string, Exception?> LogDeadLettered = LoggerMessage.Define<Guid, string, string>(
        LogLevel.Warning,
        new EventId(6005, "ConnectRecordDeadLettered"),
        "Sync run {RunId}: record {ExternalId} sent to dead letters ({Reason}).");

    private static readonly Action<ILogger, Guid, string, Exception?> LogRunFinished = LoggerMessage.Define<Guid, string>(
        LogLevel.Information, new EventId(6006, "ConnectRunFinished"), "Sync run {RunId} finished with status {Status}.");

    private static readonly Action<ILogger, Guid, string, Exception?> LogRunFailed = LoggerMessage.Define<Guid, string>(
        LogLevel.Error, new EventId(6007, "ConnectRunFailed"), "Sync run {RunId} failed: {Error}");

    private static readonly Action<ILogger, Guid, Exception?> LogLeaseLost = LoggerMessage.Define<Guid>(
        LogLevel.Warning,
        new EventId(6008, "ConnectRunLeaseLost"),
        "Sync run {RunId} lost its lease to a newer start and stopped without writing.");

    private static readonly Action<ILogger, Guid, string, string, Exception?> LogDeadLetterKnown = LoggerMessage.Define<Guid, string, string>(
        LogLevel.Information,
        new EventId(6009, "ConnectRecordDeadLetterKnown"),
        "Sync run {RunId}: record {ExternalId} is already in dead letters ({Reason}) with the same payload; not added again.");

    private readonly NpgsqlDataSource _dataSource;
    private readonly Dictionary<string, IErpAdapter> _adapters;
    private readonly ICredentialResolver _credentials;
    private readonly IAccountUpsertPort _accounts;
    private readonly ConnectRuntimeOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    public SyncRunner(
        NpgsqlDataSource dataSource,
        IEnumerable<IErpAdapter> adapters,
        ICredentialResolver credentials,
        IAccountUpsertPort accounts,
        ConnectRuntimeOptions options,
        TimeProvider time,
        ILogger<SyncRunner> logger)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        options.Validate();

        _dataSource = dataSource;
        _adapters = adapters.ToDictionary(a => a.AdapterType, StringComparer.Ordinal);
        _credentials = credentials;
        _accounts = accounts;
        // Copied: later changes to the caller's options object do not affect this runner.
        _options = new ConnectRuntimeOptions
        {
            PageSize = options.PageSize,
            CallTimeout = options.CallTimeout,
            MaxAttempts = options.MaxAttempts,
            BaseBackoff = options.BaseBackoff,
            MaxBackoff = options.MaxBackoff,
            LeaseDuration = options.LeaseDuration,
            FutureChangeTolerance = options.FutureChangeTolerance,
            MaxRecordsPerRun = options.MaxRecordsPerRun,
            MaxRunDuration = options.MaxRunDuration,
            MaxFieldsPerRecord = options.MaxFieldsPerRecord,
            MaxDeadLetterPayloadLength = options.MaxDeadLetterPayloadLength,
        };
        _time = time;
        _logger = logger;
    }

    public async Task<SyncRunResult> RunAsync(SyncRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.ObjectType, ConnectObjectTypes.Customers, StringComparison.Ordinal))
        {
            return new SyncObjectTypeNotSupported();
        }

        Connection? connection;
        await using (var db = NewContext())
        {
            connection = await db.Connections.AsNoTracking()
                .SingleOrDefaultAsync(c => c.CompanyId == request.CompanyId && c.Id == request.ConnectionId, cancellationToken)
                .ConfigureAwait(false);
        }

        if (connection is null)
        {
            return new SyncConnectionNotFound();
        }

        if (!connection.IsEnabled)
        {
            return new SyncConnectionDisabled();
        }

        var start = await StartAsync(connection, request, cancellationToken).ConfigureAwait(false);
        if (start.ActiveRunId is { } active)
        {
            return new SyncRunAlreadyRunning(active);
        }

        var run = new RunState(start.RunId, connection, request.ObjectType, _time.GetUtcNow());
        LogRunStarted(_logger, run.Id, connection.Id, run.ObjectType, null);
        try
        {
            var status = await ExecuteAsync(run, cancellationToken).ConfigureAwait(false);
            var summary = Summary(run);
            if (await FinishAsync(run.Connection.CompanyId, run.Id, status, summary, CancellationToken.None).ConfigureAwait(false))
            {
                LogRunFinished(_logger, run.Id, status, null);
            }
            else
            {
                LogLeaseLost(_logger, run.Id, null);
            }
        }
        catch (LeaseLostException)
        {
            LogLeaseLost(_logger, run.Id, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FinishAsync(run.Connection.CompanyId, run.Id, SyncRunStatuses.Interrupted, "Cancelled by the caller.", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Never pass the exception object to the logger or the record: its message may carry the credential.
            var summary = run.Redactor.Redact(Describe(exception), ErrorSummaryMaxLength);
            LogRunFailed(_logger, run.Id, summary, null);
            await FinishAsync(run.Connection.CompanyId, run.Id, SyncRunStatuses.Failed, summary, CancellationToken.None).ConfigureAwait(false);
        }

        return new SyncRunFinished(await SnapshotAsync(run.Connection.CompanyId, run.Id, CancellationToken.None).ConfigureAwait(false));
    }

    private async Task<string> ExecuteAsync(RunState run, CancellationToken cancellationToken)
    {
        var connection = run.Connection;
        var adapter = _adapters.GetValueOrDefault(connection.AdapterType)
            ?? throw new SyncConfigurationException("No adapter is registered for the connection's adapter type.");
        if (!adapter.SupportsProfile(connection.AdapterProfile))
        {
            throw new SyncConfigurationException("The adapter does not support the connection's version profile.");
        }

        ConnectionSettings settings;
        try
        {
            settings = ConnectionSettings.Parse(connection.Settings);
        }
        catch (FormatException exception)
        {
            throw new SyncConfigurationException("Invalid connection settings: " + exception.Message, exception);
        }

        if (string.IsNullOrWhiteSpace(connection.SecretReference))
        {
            throw new SyncConfigurationException("The connection has no credential reference.");
        }

        var credential = await _credentials.ResolveAsync(connection.SecretReference, cancellationToken).ConfigureAwait(false)
            ?? throw new SyncConfigurationException("The connection's credential reference could not be resolved (unknown, not allowed or empty).");
        if (credential.Reveal().Length < MinimumCredentialLength)
        {
            // Too weak, and redaction would match ordinary text (review L-3). The message names no value.
            throw new SyncConfigurationException($"The resolved credential is shorter than the minimum length ({MinimumCredentialLength}).");
        }

        run.Redactor = new CredentialRedactor(credential);

        var mapping = settings.Apply(adapter.DefaultCustomerMapping(connection.AdapterProfile));
        var profile = new ErpConnectionProfile(
            connection.Id, connection.CompanyId, connection.AdapterType, connection.AdapterProfile, settings.Values, connection.SecretReference, mapping);
        var source = adapter.CreateCustomerSource(profile, credential);
        var policy = new ErpCallPolicy(_options, _time)
        {
            OnRetry = (attempt, delay, failure) =>
                LogCallRetry(_logger, run.Id, attempt, run.Redactor.Redact(Describe(failure), 500), (long)delay.TotalMilliseconds, null),
        };

        var since = await ReadWatermarkAsync(run, cancellationToken).ConfigureAwait(false);
        run.Watermark = since;
        ErpChangeCursor? after = null;
        while (true)
        {
            if (!await RenewLeaseAsync(run.Connection.CompanyId, run.Id, cancellationToken).ConfigureAwait(false))
            {
                throw new LeaseLostException();
            }

            var request = new ErpPageRequest(since, after, _options.PageSize);
            var page = await policy.ExecuteAsync(token => source.ReadChangesAsync(request, token), cancellationToken).ConfigureAwait(false);
            CheckPage(page, request);
            if (page.Records.Count == 0)
            {
                break;
            }

            var counts = await ApplyPageAsync(run, page.Records, mapping, cancellationToken).ConfigureAwait(false);
            run.Totals.Add(counts);
            LogPageCommitted(_logger, run.Id, counts.Read, counts.Created, counts.Updated, counts.Skipped, counts.Failed, null);
            after = page.Records[^1].Cursor;
            if (!page.HasMore)
            {
                break;
            }

            // Run limits (review F4) apply at page boundaries, and only once the watermark has moved past the run's start
            // timestamp: the next run re-reads that timestamp (overlap), so stopping earlier could repeat the same page forever.
            var progressed = run.Watermark is { } w && (since is null || w > since);
            if (progressed && LimitReached(run))
            {
                run.StoppedAtLimit = true;
                break;
            }

            // Records are ascending: after a future-dated one, the rest of the stream is future too (review T06a-2).
            if (run.SawFutureRecord)
            {
                break;
            }

            // Hard ceiling when the watermark cannot move (review T06a-2): fail visibly instead of reading forever.
            if (!progressed && NoProgressCeilingReached(run))
            {
                throw new SyncNoProgressException(
                    "No progress possible: the run reached its no-progress ceiling (twice the record limit, or the duration limit) "
                    + "without moving the watermark past its starting timestamp.");
            }
        }

        return run.Totals.Failed > 0 ? SyncRunStatuses.Partial : SyncRunStatuses.Succeeded;
    }

    private bool LimitReached(RunState run) =>
        run.Totals.Read >= _options.MaxRecordsPerRun || _time.GetUtcNow() - run.StartedAt >= _options.MaxRunDuration;

    private bool NoProgressCeilingReached(RunState run) =>
        run.Totals.Read >= 2L * _options.MaxRecordsPerRun || _time.GetUtcNow() - run.StartedAt >= _options.MaxRunDuration;

    private static string? Summary(RunState run)
    {
        var parts = new List<string>(2);
        if (run.Totals.Failed > 0)
        {
            // Failed counts every rejected record; a record already in dead letters is not added again (review S-4).
            var known = run.Totals.DeadLettersKnown;
            parts.Add($"{run.Totals.Failed} record(s) failed: {run.Totals.Failed - known} sent to dead letters, {known} already there.");
        }

        if (run.StoppedAtLimit)
        {
            parts.Add("Stopped at the per-run limit (records or duration); the next run continues from the watermark.");
        }

        return parts.Count == 0 ? null : string.Join(' ', parts);
    }

    /// <summary>One page, one transaction (ADR-0007 safe watermark advancement).</summary>
    private async Task<Counts> ApplyPageAsync(
        RunState run,
        IReadOnlyList<ErpCustomerRecord> records,
        IReadOnlyList<FieldMapping> mapping,
        CancellationToken cancellationToken)
    {
        var connection = run.Connection;
        await using var dbConnection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await dbConnection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        await using var db = NewContext(dbConnection);
        await db.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

        // Fencing: a run whose lease was taken over (marked interrupted) must not write anything.
        var now = _time.GetUtcNow();
        if (!await RenewLeaseAsync(db, run.Connection.CompanyId, run.Id, now, cancellationToken).ConfigureAwait(false))
        {
            throw new LeaseLostException();
        }

        // Records stamped later than this are dead lettered and never move the watermark (review F2).
        var latestAccepted = now + _options.FutureChangeTolerance;
        var counts = new Counts();
        var databaseFailures = new List<string>();
        var applied = new bool[records.Count];
        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];
            counts.Read++;
            if (RecordProblem(record, run.Redactor, latestAccepted) is { } problem)
            {
                counts.Failed++;
                if (!await AddDeadLetterAsync(db, run, record, problem, now, cancellationToken).ConfigureAwait(false))
                {
                    counts.DeadLettersKnown++;
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            var link = await db.ExternalLinks
                .SingleOrDefaultAsync(
                    l => l.CompanyId == connection.CompanyId && l.ConnectionId == connection.Id
                        && l.ObjectType == run.ObjectType && l.ExternalId == record.ExternalId,
                    cancellationToken)
                .ConfigureAwait(false);

            await transaction.SaveAsync(RecordSavepoint, cancellationToken).ConfigureAwait(false);
            AccountUpsertResult result;
            try
            {
                result = await _accounts.UpsertAsync(
                    new AccountUpsertRequest(connection.CompanyId, connection.Id, run.Id, record.ExternalId, link?.AliasObjectId, Map(record, mapping)),
                    transaction,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (IsRecordDataError(exception))
            {
                // A value the database rejects is a poison record, not a page failure (review M-1); the savepoint is rolled back below.
                var state = (exception as PostgresException ?? (PostgresException)exception.InnerException!).SqlState;
                result = AccountUpsertResult.RejectedByDatabase("database:" + state, state);
            }

            // Database rejections count towards the systemic rule whether the port caught them or not (review round 3, M-1).
            if (result.Outcome == AccountUpsertOutcome.Rejected && result.DatabaseSqlState is { Length: > 0 } sqlState)
            {
                databaseFailures.Add(sqlState);
            }

            switch (result.Outcome)
            {
                case AccountUpsertOutcome.Created:
                    db.ExternalLinks.Add(new ExternalLink
                    {
                        CompanyId = connection.CompanyId,
                        ConnectionId = connection.Id,
                        ObjectType = run.ObjectType,
                        ExternalId = record.ExternalId,
                        AliasObjectId = result.AccountId ?? throw new InvalidOperationException("The CRM port created an account without an id."),
                        CreatedAt = now,
                        UpdatedAt = now,
                    });
                    counts.Created++;
                    applied[index] = true;
                    break;
                case AccountUpsertOutcome.Updated:
                    link!.UpdatedAt = now;
                    counts.Updated++;
                    applied[index] = true;
                    break;
                case AccountUpsertOutcome.Unchanged:
                    counts.Skipped++;
                    applied[index] = true;
                    break;
                default:
                    await transaction.RollbackAsync(RecordSavepoint, cancellationToken).ConfigureAwait(false);
                    counts.Failed++;
                    if (!await AddDeadLetterAsync(db, run, record, result.RejectionReason ?? "rejected", now, cancellationToken).ConfigureAwait(false))
                    {
                        counts.DeadLettersKnown++;
                    }

                    break;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.ReleaseAsync(RecordSavepoint, cancellationToken).ConfigureAwait(false);
        }

        // Every record of a (multi-record) page failing with the same SQLSTATE is a systemic fault (schema, constraint,
        // permission), not poison data: the page fails and rolls back rather than dead-lettering everything (review T06a-5).
        if (records.Count > 1 && databaseFailures.Count == records.Count && databaseFailures.Distinct(StringComparer.Ordinal).Count() == 1)
        {
            throw new SyncSystemicDatabaseException(
                $"Every record of the page failed with the same database error ({databaseFailures[0]}); treated as systemic, the page was rolled back.");
        }

        var runRow = await db.SyncRuns.SingleAsync(r => r.CompanyId == connection.CompanyId && r.Id == run.Id, cancellationToken).ConfigureAwait(false);
        runRow.RecordsRead += counts.Read;
        runRow.RecordsCreated += counts.Created;
        runRow.RecordsUpdated += counts.Updated;
        runRow.RecordsSkipped += counts.Skipped;
        runRow.RecordsFailed += counts.Failed;

        // Records are in ascending order, so future-dated ones are at the end: the watermark stops before them.
        if (records[^1].ChangedAt > latestAccepted)
        {
            run.SawFutureRecord = true;
        }

        ErpChangeCursor? last = null;
        var lastApplied = false;
        for (var i = records.Count - 1; i >= 0 && last is null; i--)
        {
            if (records[i].ChangedAt <= latestAccepted)
            {
                last = records[i].Cursor;
                lastApplied = applied[i];
            }
        }

        if (last is null)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return counts;
        }

        // The id is diagnostic only (resume reads the timestamp): it is kept for a record applied to CRM (its id is in
        // external_links already), never for a rejected one or one carrying the credential (review round 3, S-1).
        var marker = ChangeMarker.Format(last.Value, includeId: lastApplied && !run.Redactor.Contains(last.Value.ExternalId));
        var watermark = await db.SyncWatermarks
            .SingleOrDefaultAsync(
                w => w.CompanyId == connection.CompanyId && w.ConnectionId == connection.Id && w.ObjectType == run.ObjectType,
                cancellationToken)
            .ConfigureAwait(false);
        if (watermark is null)
        {
            db.SyncWatermarks.Add(new SyncWatermark
            {
                CompanyId = connection.CompanyId,
                ConnectionId = connection.Id,
                ObjectType = run.ObjectType,
                ChangeMarker = marker,
                UpdatedAt = now,
            });
        }
        else
        {
            watermark.ChangeMarker = marker;
            watermark.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        run.Watermark = last.Value.ChangedAt;
        return counts;
    }

    /// <summary>Lease-protected start; see the class summary.</summary>
    private async Task<(Guid RunId, Guid? ActiveRunId)> StartAsync(Connection connection, SyncRunRequest request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var runId = Guid.CreateVersion7();
            await using var dbConnection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = await dbConnection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            await using var db = NewContext(dbConnection);
            await db.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
            var now = _time.GetUtcNow();
            var interruption = $"Lease expired without renewal (worker stopped or stalled); interrupted by run {runId}, "
                + "which resumes from the last committed watermark.";

            var interrupted = await Running(db, connection.CompanyId, connection.Id, request.ObjectType)
                .Where(r => r.LeaseExpiresAt < now)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.Status, SyncRunStatuses.Interrupted)
                        .SetProperty(r => r.FinishedAt, now)
                        .SetProperty(r => r.ErrorSummary, interruption),
                    cancellationToken)
                .ConfigureAwait(false);

            var active = await Running(db, connection.CompanyId, connection.Id, request.ObjectType).Select(r => (Guid?)r.Id)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (active is not null)
            {
                return (Guid.Empty, active);
            }

            db.SyncRuns.Add(new SyncRun
            {
                Id = runId,
                CompanyId = connection.CompanyId,
                ConnectionId = connection.Id,
                ObjectType = request.ObjectType,
                Status = SyncRunStatuses.Running,
                StartedAt = now,
                LeaseExpiresAt = now + _options.LeaseDuration,
                TriggeredBy = request.TriggeredBy,
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                if (interrupted > 0)
                {
                    LogInterruptedPrevious(_logger, runId, connection.Id, interrupted, null);
                }

                return (runId, null);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "ux_sync_runs_one_running_per_connection_object",
            })
            {
                // A concurrent start won the race. Report its run, or retry once if it has already ended.
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                await using var check = NewContext();
                var winner = await Running(check, connection.CompanyId, connection.Id, request.ObjectType).Select(r => (Guid?)r.Id)
                    .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
                if (winner is not null || attempt >= 3)
                {
                    return (Guid.Empty, winner ?? throw new InvalidOperationException("Concurrent sync start could not be resolved.", exception));
                }
            }
        }
    }

    private static IQueryable<SyncRun> Running(ConnectDbContext db, Guid companyId, Guid connectionId, string objectType) =>
        db.SyncRuns.Where(r => r.CompanyId == companyId && r.ConnectionId == connectionId && r.ObjectType == objectType && r.Status == SyncRunStatuses.Running);

    private async Task<bool> RenewLeaseAsync(Guid companyId, Guid runId, CancellationToken cancellationToken)
    {
        await using var db = NewContext();
        return await RenewLeaseAsync(db, companyId, runId, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> RenewLeaseAsync(ConnectDbContext db, Guid companyId, Guid runId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var leaseUntil = now + _options.LeaseDuration;
        var renewed = await db.SyncRuns
            .Where(r => r.CompanyId == companyId && r.Id == runId && r.Status == SyncRunStatuses.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LeaseExpiresAt, leaseUntil), cancellationToken)
            .ConfigureAwait(false);
        return renewed == 1;
    }

    /// <summary>Ends the run if it still holds its lease (status <c>running</c>); false when a newer start took it over.</summary>
    private async Task<bool> FinishAsync(Guid companyId, Guid runId, string status, string? summary, CancellationToken cancellationToken)
    {
        await using var db = NewContext();
        var now = _time.GetUtcNow();
        var finished = await db.SyncRuns
            .Where(r => r.CompanyId == companyId && r.Id == runId && r.Status == SyncRunStatuses.Running)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, status)
                    .SetProperty(r => r.FinishedAt, now)
                    .SetProperty(r => r.ErrorSummary, summary),
                cancellationToken)
            .ConfigureAwait(false);
        return finished == 1;
    }

    private async Task<DateTimeOffset?> ReadWatermarkAsync(RunState run, CancellationToken cancellationToken)
    {
        await using var db = NewContext();
        var marker = await db.SyncWatermarks.AsNoTracking()
            .Where(w => w.CompanyId == run.Connection.CompanyId && w.ConnectionId == run.Connection.Id && w.ObjectType == run.ObjectType)
            .Select(w => w.ChangeMarker)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return marker is null ? null : ChangeMarker.ParseTimestamp(marker);
    }

    private async Task<SyncRunSnapshot> SnapshotAsync(Guid companyId, Guid runId, CancellationToken cancellationToken)
    {
        await using var db = NewContext();
        var r = await db.SyncRuns.AsNoTracking().SingleAsync(r => r.CompanyId == companyId && r.Id == runId, cancellationToken).ConfigureAwait(false);
        return new SyncRunSnapshot(
            r.Id,
            r.CompanyId,
            r.ConnectionId,
            r.ObjectType,
            r.Status,
            r.StartedAt,
            r.FinishedAt,
            r.RecordsRead,
            r.RecordsCreated,
            r.RecordsUpdated,
            r.RecordsSkipped,
            r.RecordsFailed,
            r.ErrorSummary);
    }

    /// <summary>
    /// Verifies the <see cref="IErpCustomerSource"/> contract, so that a faulty adapter cannot corrupt the watermark: at
    /// most the page size, non-null ids, every record at or after the watermark and strictly ascending after the cursor.
    /// </summary>
    private static void CheckPage(ErpPage<ErpCustomerRecord> page, ErpPageRequest request)
    {
        if (page?.Records is null || page.Records.Count > request.PageSize)
        {
            throw new InvalidOperationException("The adapter returned no page or more records than requested.");
        }

        var previous = request.After;
        foreach (var record in page.Records)
        {
            if (record?.ExternalId is null || record.Fields is null)
            {
                throw new InvalidOperationException("The adapter returned a record without an external id or fields.");
            }

            if ((request.ChangedSince is { } since && record.ChangedAt < since) || (previous is { } p && record.Cursor <= p))
            {
                throw new InvalidOperationException("The adapter returned records out of (change timestamp, external id) order.");
            }

            previous = record.Cursor;
        }
    }

    /// <summary>A value-free reason when a record must not reach CRM at all.</summary>
    private string? RecordProblem(ErpCustomerRecord record, CredentialRedactor redactor, DateTimeOffset latestAccepted)
    {
        // First, so that the checks below stay bounded (review F4).
        if (record.Fields.Count > _options.MaxFieldsPerRecord)
        {
            return "invalid:too-many-fields";
        }

        if (redactor.Contains(record.ExternalId) || record.Fields.Any(f => redactor.Contains(f.Key) || redactor.Contains(f.Value)))
        {
            return "credential-in-record";
        }

        // PostgreSQL rejects NUL in text/jsonb (22021/22P05): such a record would fail its page on every run (review M-1).
        if (TextChecks.HasControlCharacter(record.ExternalId) || record.Fields.Any(f => TextChecks.HasControlCharacter(f.Key) || TextChecks.HasControlCharacter(f.Value)))
        {
            return "invalid:control-character";
        }

        // Npgsql cannot encode a lone UTF-16 surrogate (EncoderFallbackException, client side): review T06a-3.
        if (!TextChecks.IsWellFormedUtf16(record.ExternalId) || record.Fields.Any(f => !TextChecks.IsWellFormedUtf16(f.Key) || !TextChecks.IsWellFormedUtf16(f.Value)))
        {
            return "invalid:encoding";
        }

        if (record.ExternalId.Length is 0 or > ExternalIdMaxLength)
        {
            return "invalid:external-id";
        }

        return record.ChangedAt > latestAccepted ? "invalid:changed-at:future" : null;
    }

    /// <summary>A database data or integrity error caused by one record's values (SQLSTATE classes 22 and 23).</summary>
    private static bool IsRecordDataError(Exception exception) =>
        (exception as PostgresException ?? exception.InnerException as PostgresException) is { SqlState: var state }
        && (state.StartsWith("22", StringComparison.Ordinal) || state.StartsWith("23", StringComparison.Ordinal));

    private static List<AccountFieldValue> Map(ErpCustomerRecord record, IReadOnlyList<FieldMapping> mapping) =>
        mapping
            .Where(m => record.Fields.ContainsKey(m.SourceField))
            .Select(m => new AccountFieldValue(m.Target, record.Fields[m.SourceField], m.Owner))
            .ToList();

    /// <returns>False when the same record was already dead-lettered (no new row).</returns>
    private async Task<bool> AddDeadLetterAsync(
        ConnectDbContext db, RunState run, ErpCustomerRecord record, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Values are redacted before serialisation (JSON escaping would otherwise hide a credential from the redactor,
        // and jsonb would store it unescaped).
        var externalId = TextChecks.Clean(run.Redactor.Redact(record.ExternalId, ExternalIdMaxLength));
        var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["externalId"] = externalId,
            ["changedAt"] = record.ChangedAt.ToUniversalTime(),
            ["fieldCount"] = record.Fields.Count,
        };
        var json = record.Fields.Count > _options.MaxFieldsPerRecord ? null : FieldsPayload(run, record, payload);
        if (json is null || json.Length > _options.MaxDeadLetterPayloadLength)
        {
            // Minimal payload (review F4): identifies the record without its fields.
            payload.Remove("fields");
            payload["truncated"] = true;
            json = JsonSerializer.Serialize(payload);
        }

        var safeReason = run.Redactor.Redact(reason, ErrorSummaryMaxLength);
        var storedId = externalId.Length == 0 ? null : externalId;

        // The same record is already dead-lettered (overlap re-read, or a future-dated record seen on every run): no new
        // row (review T06a-L3). Only when the stored id IS the raw id — nothing changed by cleaning, redaction or
        // truncation — otherwise distinct raw ids could collapse into one row (review round 3, S-2); such records get a
        // row per read. An empty id is stored as null and is unchanged, so it is checked too; null-id records then merge
        // only when their whole payload (change timestamp and fields) is the same (L-2). The payload is compared as
        // jsonb: the change timestamp stays the JSON string written here (no timestamptz rounding, review T06a-L3), and
        // the id parameter is typed text so that a null compares correctly.
        if (string.Equals(externalId, record.ExternalId, StringComparison.Ordinal))
        {
            var exists = await db.Database.SqlQuery<bool>(
                    $"""
                    SELECT EXISTS (
                        SELECT 1 FROM connect.dead_letters
                        WHERE company_id = {run.Connection.CompanyId} AND connection_id = {run.Connection.Id} AND object_type = {run.ObjectType}
                          AND external_id IS NOT DISTINCT FROM CAST({storedId} AS text) AND reason = {safeReason}
                          AND payload = CAST({json} AS jsonb)) AS "Value"
                    """)
                .SingleAsync(cancellationToken)
                .ConfigureAwait(false);
            if (exists)
            {
                LogDeadLetterKnown(_logger, run.Id, externalId, safeReason, null);
                return false;
            }
        }

        // Connection and run come from this run (T02 review F-6: the database does not tie them together).
        db.DeadLetters.Add(new DeadLetter
        {
            CompanyId = run.Connection.CompanyId,
            ConnectionId = run.Connection.Id,
            SyncRunId = run.Id,
            ObjectType = run.ObjectType,
            ExternalId = storedId,
            Reason = safeReason,
            Payload = json,
            CreatedAt = now,
        });
        LogDeadLettered(_logger, run.Id, externalId, safeReason, null);
        return true;
    }

    /// <summary>The payload with redacted, cleaned fields, serialised.</summary>
    private static string FieldsPayload(RunState run, ErpCustomerRecord record, Dictionary<string, object?> payload)
    {
        // Keys may collide after redaction, cleaning or truncation (review F3): the first one wins, later ones get a suffix.
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var field in record.Fields)
        {
            var cleanKey = TextChecks.Clean(run.Redactor.Redact(field.Key, PayloadValueMaxLength));
            var key = cleanKey;
            for (var n = 2; fields.ContainsKey(key); n++)
            {
                key = cleanKey + "#" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            fields.Add(key, field.Value is null ? null : TextChecks.Clean(run.Redactor.Redact(field.Value, PayloadValueMaxLength)));
        }

        payload["fields"] = fields;
        return JsonSerializer.Serialize(payload);
    }

    /// <summary>"Type: message" for the exception and its inner exceptions (at most 4 levels). Redact before use.</summary>
    private static string Describe(Exception exception)
    {
        var parts = new List<string>();
        for (var current = exception; current is not null && parts.Count < 4; current = current.InnerException)
        {
            parts.Add(current is SyncConfigurationException or SyncNoProgressException or SyncSystemicDatabaseException ? current.Message : $"{current.GetType().Name}: {current.Message}");
        }

        return string.Join(" <- ", parts);
    }

    private ConnectDbContext NewContext() =>
        new(new DbContextOptionsBuilder<ConnectDbContext>().UseNpgsql(_dataSource).Options);

    private static ConnectDbContext NewContext(NpgsqlConnection connection) =>
        new(new DbContextOptionsBuilder<ConnectDbContext>().UseNpgsql(connection).Options);

    private sealed class RunState
    {
        public RunState(Guid id, Connection connection, string objectType, DateTimeOffset startedAt)
        {
            Id = id;
            Connection = connection;
            ObjectType = objectType;
            StartedAt = startedAt;
        }

        public Guid Id { get; }

        public DateTimeOffset StartedAt { get; }

        /// <summary>Timestamp of the committed watermark (null before the first one).</summary>
        public DateTimeOffset? Watermark { get; set; }

        public bool StoppedAtLimit { get; set; }

        /// <summary>A page held a record dated beyond now + the tolerance: the rest of the stream is later still.</summary>
        public bool SawFutureRecord { get; set; }

        public Connection Connection { get; }

        public string ObjectType { get; }

        public CredentialRedactor Redactor { get; set; } = CredentialRedactor.None;

        public Counts Totals { get; } = new();
    }

    private sealed class Counts
    {
        public int Read { get; set; }

        public int Created { get; set; }

        public int Updated { get; set; }

        public int Skipped { get; set; }

        public int Failed { get; set; }

        /// <summary>Failed records already in dead letters (no new row); included in <see cref="Failed"/>.</summary>
        public int DeadLettersKnown { get; set; }

        public void Add(Counts other)
        {
            Read += other.Read;
            Created += other.Created;
            Updated += other.Updated;
            Skipped += other.Skipped;
            Failed += other.Failed;
            DeadLettersKnown += other.DeadLettersKnown;
        }
    }

    private sealed class LeaseLostException : Exception
    {
    }
}

/// <summary>The connection cannot be synced as configured (adapter, profile, settings or credential reference).</summary>
public sealed class SyncConfigurationException : Exception
{
    public SyncConfigurationException()
    {
    }

    public SyncConfigurationException(string message)
        : base(message)
    {
    }

    public SyncConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The watermark cannot move and the run hit its no-progress ceiling (review T06a-2). The message holds no value.</summary>
public sealed class SyncNoProgressException : Exception
{
    public SyncNoProgressException()
    {
    }

    public SyncNoProgressException(string message)
        : base(message)
    {
    }

    public SyncNoProgressException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Every record of a page failed with the same SQLSTATE (review T06a-5). The message holds no value.</summary>
public sealed class SyncSystemicDatabaseException : Exception
{
    public SyncSystemicDatabaseException()
    {
    }

    public SyncSystemicDatabaseException(string message)
        : base(message)
    {
    }

    public SyncSystemicDatabaseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
