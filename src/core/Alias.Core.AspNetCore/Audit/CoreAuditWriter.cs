using System.Diagnostics;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// <see cref="IAuditWriter"/> for Core (writer contract for T04):
/// <list type="bullet">
/// <item>Persists <b>only its own row</b>, through a short-lived <see cref="CoreDbContext"/> on the request context's
/// connection; it never flushes the caller's pending changes (review H-01: a failed Identity update must not be replayed by
/// the audit save).</item>
/// <item>When the request's <see cref="CoreDbContext"/> has an open transaction, the row joins it (commits or rolls back with
/// the change it describes); otherwise it is written in its own implicit transaction.</item>
/// <item>Plain INSERT (no store-generated value, no RETURNING, never read back): the runtime role has INSERT but no SELECT
/// on <c>core.audit_events</c>.</item>
/// </list>
/// </summary>
internal sealed class CoreAuditWriter : IAuditWriter
{
    private const int ActorDisplayMax = 200;

    private const int ObjectIdMax = 100;

    private const int CorrelationIdMax = 100;

    private readonly CoreDbContext _db;

    private readonly TimeProvider _time;

    private readonly IHttpContextAccessor _http;

    private readonly ILoggerFactory _loggerFactory;

    public CoreAuditWriter(CoreDbContext db, TimeProvider time, IHttpContextAccessor http, ILoggerFactory loggerFactory)
    {
        _db = db;
        _time = time;
        _http = http;
        _loggerFactory = loggerFactory;
    }

    public async Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var row = new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = _time.GetUtcNow(),
            ActorId = entry.ActorId,
            ActorDisplay = Truncate(entry.ActorDisplay, ActorDisplayMax) ?? AuditActors.Anonymous,
            CompanyId = entry.CompanyId,
            Action = entry.Action,
            ObjectType = entry.ObjectType,
            ObjectId = Truncate(entry.ObjectId, ObjectIdMax),
            Outcome = entry.Outcome,
            CorrelationId = Truncate(entry.CorrelationId ?? CurrentCorrelationId(), CorrelationIdMax),
        };

        var options = new DbContextOptionsBuilder<CoreDbContext>();
        CoreDbContext.ConfigureNpgsql(options, _db.Database.GetDbConnection());

        // The short-lived context is not created by DI: hand it the host's logger factory so EF diagnostics reach the app logs.
        options.UseLoggerFactory(_loggerFactory);
        var audit = new CoreDbContext(options.Options);
        await using (audit.ConfigureAwait(false))
        {
            if (_db.Database.CurrentTransaction is { } transaction)
            {
                await audit.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken).ConfigureAwait(false);
            }

            audit.AuditEvents.Add(row);
            await audit.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private string? CurrentCorrelationId() =>
        Activity.Current is { } activity ? activity.TraceId.ToHexString() : _http.HttpContext?.TraceIdentifier;

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
