namespace Alias.Core.Audit;

/// <summary>
/// One append-only audit record (ADR-0006). Stored in <c>core.audit_events</c>; the runtime role may only insert,
/// and reads go through the company-filtered view <c>core.company_audit_events</c>.
/// </summary>
public sealed class AuditEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>User id; null for system actors (see <see cref="ActorDisplay"/>, e.g. <c>system:connect</c>) or unknown users.</summary>
    public Guid? ActorId { get; set; }

    public required string ActorDisplay { get; set; }

    /// <summary>
    /// Null only for tenant-level events (e.g. login). Deliberately not a foreign key: a denied request naming a
    /// non-existent company must still be audited.
    /// </summary>
    public Guid? CompanyId { get; set; }

    public required string Action { get; set; }

    public string? ObjectType { get; set; }

    public string? ObjectId { get; set; }

    /// <summary>One of <see cref="AuditOutcomes"/>.</summary>
    public required string Outcome { get; set; }

    public string? CorrelationId { get; set; }

    /// <summary>Truncated client IP (final rule with the legal review D-12).</summary>
    public string? ClientIp { get; set; }

    /// <summary>Field-level before/after as JSON, with secrets and sensitive fields redacted.</summary>
    public string? Changes { get; set; }
}

/// <summary>Allowed values of <see cref="AuditEvent.Outcome"/> (checked by the database).</summary>
public static class AuditOutcomes
{
    public const string Success = "success";

    public const string Denied = "denied";

    public const string Failed = "failed";
}
