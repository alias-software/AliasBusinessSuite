using Alias.Core.Companies;

namespace Alias.Connect.Runtime.Persistence;

/// <summary>A configured ERP connection of one company (ADR-0007). Holds a secret <b>reference</b>, never the secret.</summary>
public sealed class Connection : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    /// <summary>Adapter type, e.g. <c>mock</c>.</summary>
    public required string AdapterType { get; set; }

    /// <summary>Adapter version profile, e.g. <c>mock-v1</c>.</summary>
    public required string AdapterProfile { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>Non-secret settings as JSON.</summary>
    public string? Settings { get; set; }

    /// <summary>Reference to the credential in the secret store (e.g. an environment variable name).</summary>
    public string? SecretReference { get; set; }

    public bool IsEnabled { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Link between an ERP record and an ALIAS object, unique per (company, connection, object type, external id).</summary>
public sealed class ExternalLink : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid ConnectionId { get; set; }

    /// <summary>Business object type, e.g. <c>customers</c>.</summary>
    public required string ObjectType { get; set; }

    public required string ExternalId { get; set; }

    /// <summary>Id of the ALIAS object (e.g. a CRM account). Not a foreign key: Connect never references product tables.</summary>
    public Guid AliasObjectId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Status values of <see cref="SyncRun.Status"/> (checked by the database).</summary>
public static class SyncRunStatuses
{
    public const string Running = "running";

    public const string Succeeded = "succeeded";

    public const string Failed = "failed";

    public const string Partial = "partial";

    public const string Interrupted = "interrupted";
}

/// <summary>One synchronisation run (ADR-0007). At most one <c>running</c> run per (connection, object type).</summary>
public sealed class SyncRun : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid ConnectionId { get; set; }

    public required string ObjectType { get; set; }

    /// <summary>One of <see cref="SyncRunStatuses"/>.</summary>
    public required string Status { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Null exactly while the run is <c>running</c>.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Lease renewed while working; required while <c>running</c>.</summary>
    public DateTimeOffset? LeaseExpiresAt { get; set; }

    /// <summary>User who started the run; null for system-triggered runs.</summary>
    public Guid? TriggeredBy { get; set; }

    public int RecordsRead { get; set; }

    public int RecordsCreated { get; set; }

    public int RecordsUpdated { get; set; }

    public int RecordsSkipped { get; set; }

    public int RecordsFailed { get; set; }

    /// <summary>Error summary with credentials redacted.</summary>
    public string? ErrorSummary { get; set; }
}

/// <summary>Highest change marker fully processed per (connection, object type) (ADR-0007 safe watermark).</summary>
public sealed class SyncWatermark : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid ConnectionId { get; set; }

    public required string ObjectType { get; set; }

    /// <summary>Adapter-defined, ordered change marker (e.g. an ISO timestamp plus external id).</summary>
    public required string ChangeMarker { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A record that could not be processed during a run, kept durably with its reason.</summary>
public sealed class DeadLetter : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid ConnectionId { get; set; }

    public Guid SyncRunId { get; set; }

    public required string ObjectType { get; set; }

    public string? ExternalId { get; set; }

    public required string Reason { get; set; }

    /// <summary>Redacted payload as JSON.</summary>
    public string? Payload { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
