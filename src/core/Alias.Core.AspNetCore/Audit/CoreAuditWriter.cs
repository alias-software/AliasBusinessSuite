using System.Diagnostics;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// <see cref="IAuditWriter"/> on the request's <see cref="CoreDbContext"/> (scoped). Adds the row and calls
/// <c>SaveChanges</c>: inside the caller's transaction when one is open on the context, otherwise in its own. The entity
/// has no store-generated value, so EF issues a plain INSERT (no RETURNING): the runtime role has INSERT but no SELECT on
/// <c>core.audit_events</c>. The row is detached afterwards so it is never read back through the context.
/// </summary>
internal sealed class CoreAuditWriter : IAuditWriter
{
    private const int ActorDisplayMax = 200;

    private const int ObjectIdMax = 100;

    private const int CorrelationIdMax = 100;

    private readonly CoreDbContext _db;

    private readonly TimeProvider _time;

    private readonly IHttpContextAccessor _http;

    public CoreAuditWriter(CoreDbContext db, TimeProvider time, IHttpContextAccessor http)
    {
        _db = db;
        _time = time;
        _http = http;
    }

    public async Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var row = new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = _time.GetUtcNow().ToUniversalTime(),
            ActorId = entry.ActorId,
            ActorDisplay = Truncate(entry.ActorDisplay, ActorDisplayMax) ?? AuditActors.Anonymous,
            CompanyId = entry.CompanyId,
            Action = entry.Action,
            ObjectType = entry.ObjectType,
            ObjectId = Truncate(entry.ObjectId, ObjectIdMax),
            Outcome = entry.Outcome,
            CorrelationId = Truncate(entry.CorrelationId ?? CurrentCorrelationId(), CorrelationIdMax),
        };

        _db.AuditEvents.Add(row);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _db.Entry(row).State = EntityState.Detached;
        }
    }

    private string? CurrentCorrelationId() =>
        Activity.Current is { } activity ? activity.TraceId.ToHexString() : _http.HttpContext?.TraceIdentifier;

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
