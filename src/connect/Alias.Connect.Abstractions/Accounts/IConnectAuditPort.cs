using System.Data.Common;
using System.Text;
using Alias.Core.Domain;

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

/// <summary>
/// Field-level before/after of one change, with the storage rule of its values. The writer of the change gives the
/// classification, because it knows the field (review gate #2, G2-04): the port never guesses it from the name.
/// <see cref="object.ToString"/> prints no value.
/// </summary>
public sealed record ConnectFieldChange(string? Before, string? After, AuditFieldClassification Classification)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Classification = ").Append(Classification);
        return true;
    }
}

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
    IReadOnlyDictionary<string, ConnectFieldChange> Changes);
