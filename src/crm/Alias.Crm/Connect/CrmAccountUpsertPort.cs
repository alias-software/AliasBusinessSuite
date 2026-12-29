using System.Data.Common;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Profiles;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Companies.Persistence;
using Alias.Crm.Accounts;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Crm.Connect;

/// <summary>
/// CRM implementation of the Connect upsert port (ADR-0007 "Data ownership"): CRM owns accounts; Connect calls this
/// in-process inside its page transaction. Company-scoped twice: every query filters on the request's company, and the context
/// carries the host's company scope (filters and write guard, security gate F-10). Server-managed
/// metadata (<c>source = erp</c>, UTC times, no user), audited as <c>system:connect</c> through
/// <see cref="IConnectAuditPort"/> in the same transaction. ALIAS-owned fields are set when an account is created and
/// never overwritten afterwards; ERP-owned fields always take the ERP value (a local edit is overwritten and the change is
/// audited with before/after). ERP data is untrusted: it is normalised and validated with <see cref="AccountRules"/>, the same
/// rules as the accounts API, before any write.
/// </summary>
public sealed class CrmAccountUpsertPort : IAccountUpsertPort
{
    private readonly ICompanyScopedDbContextFactory<CrmDbContext> _contexts;
    private readonly IConnectAuditPort _audit;
    private readonly TimeProvider _time;

    public CrmAccountUpsertPort(ICompanyScopedDbContextFactory<CrmDbContext> contexts, IConnectAuditPort audit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(contexts);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(time);
        _contexts = contexts;
        _audit = audit;
        _time = time;
    }

    public async Task<AccountUpsertResult> UpsertAsync(AccountUpsertRequest request, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(transaction);
        var values = Normalize(request.Fields);

        await using var db = _contexts.Create(transaction);
        try
        {
            return request.LinkedAccountId is { } accountId
                ? await UpdateAsync(db, request, accountId, values, transaction, cancellationToken).ConfigureAwait(false)
                : await CreateAsync(db, request, values, transaction, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: var state } postgres
            && state.StartsWith("23", StringComparison.Ordinal))
        {
            // Integrity violation (e.g. a concurrent code): a record-level rejection; the caller rolls back its savepoint.
            // The SQLSTATE goes back structured, so the runtime can detect a systemic fault (review round 3, M-1).
            return AccountUpsertResult.RejectedByDatabase("constraint:" + (postgres.ConstraintName ?? state), state);
        }
    }

    private async Task<AccountUpsertResult> CreateAsync(
        CrmDbContext db,
        AccountUpsertRequest request,
        Dictionary<AccountField, AccountFieldValue> values,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        var account = new Account { CompanyId = request.CompanyId, Name = string.Empty, Source = AccountSource.Erp };
        var changes = new Dictionary<string, ConnectFieldChange>(StringComparer.Ordinal);
        foreach (var (field, value) in values)
        {
            Set(account, field, value.Value);
            if (value.Value is not null)
            {
                changes[AuditName(field)] = Change(field, null, value.Value);
            }
        }

        if (!values.ContainsKey(AccountField.Name))
        {
            return AccountUpsertResult.Rejected("invalid:name:required");
        }

        if (Validate(account) is { } invalid)
        {
            return AccountUpsertResult.Rejected(invalid);
        }

        if (account.Code is not null && await CodeTakenAsync(db, account, cancellationToken).ConfigureAwait(false))
        {
            return AccountUpsertResult.Rejected("conflict:code");
        }

        var now = _time.GetUtcNow();
        account.CreatedAt = now;
        account.UpdatedAt = now;
        db.Accounts.Add(account);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _audit.RecordAsync(Audit(request, AccountAudit.CreatedAction, account.Id, changes), transaction, cancellationToken).ConfigureAwait(false);
        return AccountUpsertResult.Created(account.Id);
    }

    private async Task<AccountUpsertResult> UpdateAsync(
        CrmDbContext db,
        AccountUpsertRequest request,
        Guid accountId,
        Dictionary<AccountField, AccountFieldValue> values,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        var account = await db
            .FindByIdAsync(db.Accounts.Where(a => a.CompanyId == request.CompanyId), accountId, cancellationToken)
            .ConfigureAwait(false);
        if (account is null)
        {
            return AccountUpsertResult.Rejected("linked-account-missing");
        }

        var codeBefore = account.Code;
        var changes = new Dictionary<string, ConnectFieldChange>(StringComparer.Ordinal);
        foreach (var (field, value) in values)
        {
            if (value.Owner != FieldOwner.Erp)
            {
                continue; // ALIAS-owned: the sync never overwrites it.
            }

            var before = Get(account, field);
            var after = value.Value;
            if (!string.Equals(before, after, StringComparison.Ordinal))
            {
                Set(account, field, after);
                changes[AuditName(field)] = Change(field, before, after);
            }
        }

        if (changes.Count == 0)
        {
            return AccountUpsertResult.Unchanged(account.Id);
        }

        if (Validate(account) is { } invalid)
        {
            return AccountUpsertResult.Rejected(invalid);
        }

        if (account.Code is not null && !string.Equals(account.Code, codeBefore, StringComparison.Ordinal)
            && await CodeTakenAsync(db, account, cancellationToken).ConfigureAwait(false))
        {
            return AccountUpsertResult.Rejected("conflict:code");
        }

        account.UpdatedAt = _time.GetUtcNow();
        account.UpdatedBy = null;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _audit.RecordAsync(Audit(request, AccountAudit.UpdatedAction, account.Id, changes), transaction, cancellationToken).ConfigureAwait(false);
        return AccountUpsertResult.Updated(account.Id);
    }

    /// <summary>True when another account of the company has the same code, whatever its case (D-40).</summary>
    private static async Task<bool> CodeTakenAsync(CrmDbContext db, Account account, CancellationToken cancellationToken) =>
        await db.FindIdByCodeAsync(account.CompanyId, account.Code!, cancellationToken).ConfigureAwait(false) is { } id
            && id != account.Id;

    private static ConnectAuditRecord Audit(AccountUpsertRequest request, string action, Guid accountId, Dictionary<string, ConnectFieldChange> changes) =>
        new(request.CompanyId, action, AccountAudit.ObjectType, accountId, request.SyncRunId.ToString(), changes);

    /// <summary>A change with the classification declared for the field, the same as in the accounts API.</summary>
    private static ConnectFieldChange Change(AccountField field, string? before, string? after) =>
        new(before, after, AccountAudit.Fields.ClassificationOf(AuditName(field)));

    /// <summary>Normalises every value with <see cref="AccountRules"/>; the last value of a field wins.</summary>
    private static Dictionary<AccountField, AccountFieldValue> Normalize(IReadOnlyList<AccountFieldValue> fields)
    {
        var values = new Dictionary<AccountField, AccountFieldValue>();
        foreach (var field in fields)
        {
            var value = field.Field switch
            {
                AccountField.CountryCode => AccountRules.NormalizeCountry(field.Value),
                AccountField.Code => AccountRules.NormalizeCode(field.Value),
                AccountField.Phone => AccountRules.NormalizePhone(field.Value),
                _ => AccountRules.NormalizeText(field.Value),
            };
            values[field.Field] = field with { Value = value };
        }

        return values;
    }

    /// <summary>The first broken account rule as a value-free reason code, or null.</summary>
    private static string? Validate(Account account)
    {
        var violations = AccountRules.Validate(new AccountInput(
            account.Name,
            account.Code,
            account.Ice,
            account.Email,
            account.Phone,
            account.City,
            account.CountryCode));
        return violations.Count == 0 ? null : ReasonCode(violations[0]);
    }

    /// <summary>
    /// The port's reason codes, stored in dead letters and unchanged by the shared rules: <c>invalid:&lt;field&gt;:&lt;rule&gt;</c>.
    /// Fields with a format (ICE, e-mail, country) report every failure as <c>format</c>; a control or format character in another
    /// field uses the runtime's own code for it.
    /// </summary>
    private static string ReasonCode(AccountRuleViolation violation) => violation.Field switch
    {
        "ice" => "invalid:ice:format",
        "email" => "invalid:email:format",
        "countryCode" => "invalid:country_code:format",
        _ => violation.Rule switch
        {
            AccountRule.InvalidCharacters => "invalid:control-character",
            AccountRule.Required => "invalid:" + violation.Field + ":required",
            _ => "invalid:" + violation.Field + ":length",
        },
    };

    private static string? Get(Account account, AccountField field) => field switch
    {
        AccountField.Name => account.Name,
        AccountField.Code => account.Code,
        AccountField.Ice => account.Ice,
        AccountField.Email => account.Email,
        AccountField.Phone => account.Phone,
        AccountField.City => account.City,
        AccountField.CountryCode => account.CountryCode,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private static void Set(Account account, AccountField field, string? value)
    {
        switch (field)
        {
            case AccountField.Name:
                account.Name = value ?? string.Empty;
                break;
            case AccountField.Code:
                account.Code = value;
                break;
            case AccountField.Ice:
                account.Ice = value;
                break;
            case AccountField.Email:
                account.Email = value;
                break;
            case AccountField.Phone:
                account.Phone = value;
                break;
            case AccountField.City:
                account.City = value;
                break;
            case AccountField.CountryCode:
                account.CountryCode = AccountRules.NormalizeCountry(value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(field));
        }
    }

    /// <summary>Audit <c>changes</c> keys: the names declared in <see cref="AccountAudit.Fields"/>.</summary>
    private static string AuditName(AccountField field) => field switch
    {
        AccountField.Name => "name",
        AccountField.Code => "code",
        AccountField.Ice => "ice",
        AccountField.Email => "email",
        AccountField.Phone => "phone",
        AccountField.City => "city",
        AccountField.CountryCode => "country_code",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
}
