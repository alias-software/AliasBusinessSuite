using System.Data.Common;
using System.Text.RegularExpressions;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Profiles;
using Alias.Crm.Accounts;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Crm.Connect;

/// <summary>
/// CRM implementation of the Connect upsert port (ADR-0007 "Data ownership"): CRM owns accounts; Connect calls this
/// in-process inside its page transaction. Company-scoped (every query filters on the request's company), server-managed
/// metadata (<c>source = erp</c>, UTC times, no user), audited as <c>system:connect</c> through
/// <see cref="IConnectAuditPort"/> in the same transaction. ALIAS-owned fields are set when an account is created and
/// never overwritten afterwards; ERP-owned fields always take the ERP value (a local edit is overwritten and the change is
/// audited with before/after). ERP data is untrusted: it is validated with the M1 §3 rules (D-10) before any write.
/// Minimal by design — the CRM accounts API and its validation are T05.
/// </summary>
public sealed partial class CrmAccountUpsertPort : IAccountUpsertPort
{
    public const string AuditObjectType = "crm.account";

    public const string CreatedAction = "crm.account.created";

    public const string UpdatedAction = "crm.account.updated";

    private const string DefaultCountry = "MA";

    private readonly IConnectAuditPort _audit;
    private readonly TimeProvider _time;

    public CrmAccountUpsertPort(IConnectAuditPort audit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(time);
        _audit = audit;
        _time = time;
    }

    public async Task<AccountUpsertResult> UpsertAsync(AccountUpsertRequest request, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(transaction);
        var connection = transaction.Connection ?? throw new ArgumentException("The transaction has no connection.", nameof(transaction));
        var values = Normalize(request.Fields);

        await using var db = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(connection).Options);
        await db.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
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
        var changes = new Dictionary<string, AuditFieldChange>(StringComparer.Ordinal);
        foreach (var (field, value) in values)
        {
            var applied = field == AccountField.CountryCode ? value.Value ?? DefaultCountry : value.Value;
            Set(account, field, applied);
            if (applied is not null)
            {
                changes[AuditName(field)] = new AuditFieldChange(null, applied);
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
        await _audit.RecordAsync(Audit(request, CreatedAction, account.Id, changes), transaction, cancellationToken).ConfigureAwait(false);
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
        var account = await db.Accounts
            .SingleOrDefaultAsync(a => a.CompanyId == request.CompanyId && a.Id == accountId, cancellationToken)
            .ConfigureAwait(false);
        if (account is null)
        {
            return AccountUpsertResult.Rejected("linked-account-missing");
        }

        var codeBefore = account.Code;
        var changes = new Dictionary<string, AuditFieldChange>(StringComparer.Ordinal);
        foreach (var (field, value) in values)
        {
            if (value.Owner != FieldOwner.Erp)
            {
                continue; // ALIAS-owned: the sync never overwrites it.
            }

            var before = Get(account, field);
            var after = field == AccountField.CountryCode ? value.Value ?? DefaultCountry : value.Value;
            if (!string.Equals(before, after, StringComparison.Ordinal))
            {
                Set(account, field, after);
                changes[AuditName(field)] = new AuditFieldChange(before, after);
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
        await _audit.RecordAsync(Audit(request, UpdatedAction, account.Id, changes), transaction, cancellationToken).ConfigureAwait(false);
        return AccountUpsertResult.Updated(account.Id);
    }

    private static Task<bool> CodeTakenAsync(CrmDbContext db, Account account, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(a => a.CompanyId == account.CompanyId && a.Code == account.Code && a.Id != account.Id, cancellationToken);

    private static ConnectAuditRecord Audit(AccountUpsertRequest request, string action, Guid accountId, Dictionary<string, AuditFieldChange> changes) =>
        new(request.CompanyId, action, AuditObjectType, accountId, request.SyncRunId.ToString(), changes);

    /// <summary>Trims values, maps blanks to null and upper-cases the country code; the last value of a field wins.</summary>
    private static Dictionary<AccountField, AccountFieldValue> Normalize(IReadOnlyList<AccountFieldValue> fields)
    {
        var values = new Dictionary<AccountField, AccountFieldValue>();
        foreach (var field in fields)
        {
            var value = string.IsNullOrWhiteSpace(field.Value) ? null : field.Value.Trim();
            if (field.Field == AccountField.CountryCode)
            {
                value = value?.ToUpperInvariant();
            }

            values[field.Field] = field with { Value = value };
        }

        return values;
    }

    /// <summary>
    /// M1 §3 (D-10) account rules; returns a value-free reason code or null. Lengths are counted as PostgreSQL counts
    /// them (<c>char_length</c>, <c>varchar(n)</c>: code points), not in UTF-16 units, so a character outside the Basic
    /// Multilingual Plane can never pass here and then fail a database check (review round 4, L-B).
    /// </summary>
    private static string? Validate(Account account)
    {
        if (TextLength(account.Name) is var nameLength and (< 2 or > 200))
        {
            return nameLength == 0 ? "invalid:name:required" : "invalid:name:length";
        }

        if (account.Code is not null && TextLength(account.Code) > 30)
        {
            return "invalid:code:length";
        }

        if (account.Ice is not null && !IcePattern().IsMatch(account.Ice))
        {
            return "invalid:ice:format";
        }

        if (account.Email is not null && (TextLength(account.Email) > 254 || !EmailPattern().IsMatch(account.Email)))
        {
            return "invalid:email:format";
        }

        if (account.Phone is not null && TextLength(account.Phone) > 30)
        {
            return "invalid:phone:length";
        }

        if (account.City is not null && TextLength(account.City) > 100)
        {
            return "invalid:city:length";
        }

        return CountryPattern().IsMatch(account.CountryCode) ? null : "invalid:country_code:format";
    }

    /// <summary>The number of Unicode scalar values (an unpaired surrogate counts as one), as PostgreSQL counts characters.</summary>
    private static int TextLength(string value)
    {
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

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
                account.CountryCode = value ?? DefaultCountry;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(field));
        }
    }

    /// <summary>Audit <c>changes</c> keys: the account column names.</summary>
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

    [GeneratedRegex("^[0-9]{15}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IcePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailPattern();

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CountryPattern();
}
