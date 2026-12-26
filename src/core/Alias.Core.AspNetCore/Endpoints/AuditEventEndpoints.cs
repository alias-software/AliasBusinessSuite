using System.Globalization;
using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Core.AspNetCore.Endpoints;

/// <summary>One audit event of the active company (no client IP, no company id: data minimisation, T04 item 9).</summary>
public sealed record AuditEventItem(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string ActorDisplay,
    string Action,
    string? ObjectType,
    string? ObjectId,
    string Outcome,
    string? CorrelationId,
    JsonElement? Changes);

/// <summary>A page of audit events (ADR-0008 page/size pagination).</summary>
public sealed record AuditEventPage(IReadOnlyList<AuditEventItem> Items, int Page, int PageSize, int TotalCount);

/// <summary>
/// Audit read API (ADR-0006 "Audit access", ADR-0008, T04 brief item 9): <c>GET core/audit-events?objectId=&amp;page=&amp;pageSize=</c>.
/// <c>objectId</c>: one value of at most 100 characters without control, format or line/paragraph separator characters (F-07; Zl/Zp since round 3).
/// </summary>
public static class AuditEventEndpoints
{
    public const string AuditReadAction = "core.audit.read";

    /// <summary>Default page size (ADR-0008 sets only the maximum).</summary>
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 100;

    /// <summary>Largest page number accepted (keeps the row offset bounded).</summary>
    public const int MaxPage = 100_000;

    public const int ObjectIdMax = 100;

    public static IEndpointRouteBuilder MapAliasAuditEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/core/audit-events", ListAsync)
            .RequireAuthorization(CorePermissions.AuditRead)
            .WithName("listAuditEvents")
            .WithTags("Audit")
            .WithMetadata(
                new QueryParameterMetadata("objectId", false, "Only the events of this object.") { Maximum = ObjectIdMax },
                new QueryParameterMetadata("page", true, "Page number, from 1.") { Minimum = 1, Maximum = MaxPage, Default = 1 },
                new QueryParameterMetadata("pageSize", true, "Events per page.") { Minimum = 1, Maximum = MaxPageSize, Default = DefaultPageSize })
            .Produces<AuditEventPage>();
        return api;
    }

    /// <summary>
    /// Requires <c>core.audit.read</c> in the active company (policy). Inside one unit of work: the company is set with
    /// <c>set_config('app.company_id', @company, true)</c> (parameterised, transaction-local, so no pooled connection keeps
    /// it), the company-filtered view <c>core.company_audit_events</c> is read (tenant-level events are not returned in M1),
    /// ordered <c>occurred_at desc, id desc</c>, and one <c>core.audit.read</c> success row is written (object = the
    /// <c>objectId</c> filter).
    /// </summary>
    internal static async Task<IResult> ListAsync(
        HttpContext http,
        ICompanyContext company,
        RequestUnitOfWork unitOfWork,
        CoreDbContext db,
        IAuditWriter audit)
    {
        var cancellationToken = http.RequestAborted;
        if (company.CompanyId is not { } companyId || http.User.FindUserId() is not { } actorId)
        {
            return Problems.Forbidden();
        }

        var query = http.Request.Query;
        if (!QueryValues.TryReadInt(query, "page", 1, out var page) || page < 1 || page > MaxPage)
        {
            return Problems.SingleFieldInvalid("page", MessageKeys.ValidationPage);
        }

        if (!QueryValues.TryReadInt(query, "pageSize", DefaultPageSize, out var pageSize) || pageSize < 1 || pageSize > MaxPageSize)
        {
            return Problems.SingleFieldInvalid("pageSize", MessageKeys.ValidationPageSize);
        }

        var objectIds = query["objectId"];
        if (objectIds.Count > 1 || objectIds.ToString().Length > ObjectIdMax || HasControlOrFormat(objectIds.ToString()))
        {
            return Problems.SingleFieldInvalid("objectId", MessageKeys.ValidationObjectId);
        }

        var objectId = string.IsNullOrEmpty(objectIds.ToString()) ? null : objectIds.ToString();

        await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        await SetCompanyAsync(unitOfWork, companyId, cancellationToken).ConfigureAwait(false);

        var events = db.AuditEvents.AsNoTracking();
        if (objectId is not null)
        {
            events = events.Where(e => e.ObjectId == objectId);
        }

        var totalCount = await events.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await events
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        await audit.AppendAsync(
                new AuditEntry(
                    AuditReadAction,
                    AuditOutcomes.Success,
                    actorId,
                    http.User.Identity?.Name ?? actorId.ToString("D"),
                    companyId,
                    ObjectType: objectId is null ? null : "audit.object_filter",
                    ObjectId: objectId),
                cancellationToken)
            .ConfigureAwait(false);
        await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);

        var items = rows.Select(e => new AuditEventItem(
                e.Id,
                e.OccurredAt.ToUniversalTime(),
                e.ActorId,
                e.ActorDisplay,
                e.Action,
                e.ObjectType,
                e.ObjectId,
                e.Outcome,
                e.CorrelationId,
                ParseChanges(e.Changes)))
            .ToList();
        return TypedResults.Ok(new AuditEventPage(items, page, pageSize, totalCount));
    }

    /// <summary>Transaction-local company setting for the view (literal SQL, the company is a parameter).</summary>
    private static async Task SetCompanyAsync(RequestUnitOfWork unitOfWork, Guid companyId, CancellationToken cancellationToken)
    {
        await using var command = unitOfWork.Connection.CreateCommand();
        command.Transaction = unitOfWork.Transaction;
        command.CommandText = "SELECT set_config('app.company_id', @company, true)";
        command.Parameters.Add(new NpgsqlParameter<string>("company", companyId.ToString("D")));
        await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// True when <paramref name="value"/> holds a control (Unicode Cc, including U+0000), format (Cf: zero-width
    /// characters, bidirectional overrides, BOM, soft hyphen) or line/paragraph separator (Zl U+2028, Zp U+2029: line
    /// breaks in logs and JSON consumers) character, or an unpaired surrogate: such a filter cannot match a stored object
    /// id and would be written to the read row (security review round 2 F-07, QA round 3).
    /// </summary>
    internal static bool HasControlOrFormat(string value)
    {
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune == Rune.ReplacementChar
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return true;
            }
        }

        return false;
    }

    private static JsonElement? ParseChanges(string? changes)
    {
        if (changes is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(changes);
        return document.RootElement.Clone();
    }
}
