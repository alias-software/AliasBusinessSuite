using System.Data.Common;

namespace Alias.Connect.Abstractions.Accounts;

/// <summary>
/// Audit port for changes made by a sync (ADR-0006: audit row in the same transaction as the change; actor
/// <see cref="ConnectAudit.Actor"/>). Implemented by the Core audit service (M1 T04); Connect and CRM depend only on
/// this interface.
/// </summary>
public interface IConnectAuditPort
{
    Task RecordAsync(ConnectAuditRecord record, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>Audit constants for Connect.</summary>
public static class ConnectAudit
{
    /// <summary>Actor display of every sync change (ADR-0006/0007).</summary>
    public const string Actor = "system:connect";

    public const string Success = "success";
}

/// <summary>Field-level before/after of one change.</summary>
public sealed record AuditFieldChange(string? Before, string? After);

/// <summary>
/// One audit event of a sync change. <see cref="CorrelationId"/> is the sync run id; <see cref="Changes"/> holds the
/// changed fields only, keyed by field name.
/// </summary>
public sealed record ConnectAuditRecord(
    Guid CompanyId,
    string Action,
    string ObjectType,
    Guid ObjectId,
    string CorrelationId,
    IReadOnlyDictionary<string, AuditFieldChange> Changes);
