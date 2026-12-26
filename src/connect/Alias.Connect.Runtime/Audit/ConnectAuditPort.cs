using System.Data.Common;
using Alias.Connect.Abstractions.Accounts;
using Alias.Core.Audit;

namespace Alias.Connect.Runtime.Audit;

/// <summary>
/// <see cref="IConnectAuditPort"/> over the Core audit writer (ADR-0006, T04 item 7): one row per change, on the page
/// transaction, with actor <see cref="ConnectAudit.Actor"/>, no actor id and the sync run id as correlation id. E-mail and
/// phone are personal data: the row says that they changed, never their values.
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
                .Select(static change => new Alias.Core.Audit.AuditFieldChange(
                    change.Key, change.Value.Before, change.Value.After, Classify(change.Key)))
                .ToList());
        return _writer.AppendAsync(entry, transaction, cancellationToken);
    }

    /// <summary>Same classification as the accounts API (<c>AccountEndpoints</c>).</summary>
    private static AuditFieldClassification Classify(string field) =>
        field is "email" or "phone" ? AuditFieldClassification.Personal : AuditFieldClassification.Plain;
}
