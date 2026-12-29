using System.Data.Common;
using Alias.Connect.Abstractions.Accounts;
using Alias.Core.Audit;

namespace Alias.Connect.Runtime.Audit;

/// <summary>
/// <see cref="IConnectAuditPort"/> over the Core audit writer (ADR-0006, T04 item 7): one row per change, on the page
/// transaction, with actor <see cref="ConnectAudit.Actor"/>, no actor id and the sync run id as correlation id. Each
/// change carries its classification, given by the port that made it; a personal field is stored as changed, without values.
/// </summary>
public sealed class ConnectAuditPort : IConnectAuditPort
{
    private readonly IAuditWriter _writer;

    public ConnectAuditPort(IAuditWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    public Task RecordAsync(ConnectAuditRecord record, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(transaction);
        var entry = new AuditEntry(
            record.Action,
            AuditOutcomes.Success,
            ActorId: null,
            ConnectAudit.Actor,
            record.CompanyId,
            record.ObjectType,
            record.ObjectId.ToString("D"),
            record.CorrelationId,
            record.Changes
                .Select(static change => new AuditFieldChange(
                    change.Key, change.Value.Before, change.Value.After, change.Value.Classification))
                .ToList());
        return _writer.AppendAsync(entry, transaction, cancellationToken);
    }
}
