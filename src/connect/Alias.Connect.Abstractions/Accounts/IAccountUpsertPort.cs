using System.Data.Common;
using Alias.Connect.Abstractions.Profiles;

namespace Alias.Connect.Abstractions.Accounts;

/// <summary>
/// CRM application interface through which Connect creates or updates accounts (ADR-0007 "Data ownership": CRM owns
/// accounts, Connect never touches <c>crm</c> tables). Defined here, implemented by <c>Alias.Crm</c>. The call joins the
/// runtime's page transaction so that the account, its audit event, the external link and the watermark commit or roll
/// back together. Every change is audited as <see cref="ConnectAudit.Actor"/>.
/// </summary>
public interface IAccountUpsertPort
{
    Task<AccountUpsertResult> UpsertAsync(AccountUpsertRequest request, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>
/// One ERP customer to apply to CRM. <see cref="LinkedAccountId"/> is the account already linked to
/// (company, connection, object type, external id), or null: then a new account (<c>source = erp</c>) is created. An
/// account that is not linked (e.g. created manually) is never looked up or overwritten.
/// </summary>
public sealed record AccountUpsertRequest(
    Guid CompanyId,
    Guid ConnectionId,
    Guid SyncRunId,
    string ExternalId,
    Guid? LinkedAccountId,
    IReadOnlyList<AccountFieldValue> Fields);

/// <summary>A mapped value and its owner. A field absent from the list is left untouched.</summary>
public sealed record AccountFieldValue(AccountField Field, string? Value, FieldOwner Owner);

public enum AccountUpsertOutcome
{
    Created,
    Updated,
    Unchanged,

    /// <summary>The record cannot be applied (invalid data, code conflict, missing linked account): dead letter.</summary>
    Rejected,
}

/// <summary>
/// Result of one upsert. <see cref="RejectionReason"/> is a stable, value-free reason code (e.g.
/// <c>invalid:ice:format</c>, <c>conflict:code</c>) — it must not echo record values.
/// </summary>
public sealed record AccountUpsertResult(AccountUpsertOutcome Outcome, Guid? AccountId, string? RejectionReason)
{
    /// <summary>
    /// SQLSTATE of the database error behind a rejection (e.g. <c>23514</c>), null for a validation rejection. The
    /// runtime uses it to tell poison records from a systemic fault (every record of a page failing with the same
    /// SQLSTATE fails the page). Value-free.
    /// </summary>
    public string? DatabaseSqlState { get; init; }

    public static AccountUpsertResult Created(Guid accountId) => new(AccountUpsertOutcome.Created, accountId, null);

    public static AccountUpsertResult Updated(Guid accountId) => new(AccountUpsertOutcome.Updated, accountId, null);

    public static AccountUpsertResult Unchanged(Guid accountId) => new(AccountUpsertOutcome.Unchanged, accountId, null);

    public static AccountUpsertResult Rejected(string reason) => new(AccountUpsertOutcome.Rejected, null, reason);

    /// <summary>A rejection caused by a database error the port caught (the caller rolls back its savepoint).</summary>
    public static AccountUpsertResult RejectedByDatabase(string reason, string sqlState) =>
        new(AccountUpsertOutcome.Rejected, null, reason) { DatabaseSqlState = sqlState };
}
