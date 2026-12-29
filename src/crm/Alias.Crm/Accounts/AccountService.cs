using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Crm.Accounts;

/// <summary>What <see cref="AccountService.CreateAsync"/> did.</summary>
public abstract record AccountCreation;

public sealed record AccountCreated(Account Account) : AccountCreation
{
    /// <summary>Prints the id only: the other values may be personal data.</summary>
    public override string ToString() => $"AccountCreated {{ Id = {Account.Id} }}";
}

public sealed record AccountInvalid(IReadOnlyList<AccountRuleViolation> Violations) : AccountCreation;

/// <summary>Another account of the company has the same code (D-40).</summary>
public sealed record AccountCodeTaken : AccountCreation;

/// <summary>
/// The use cases of accounts (TD-10): rules, database and audit, no HTTP. Runs in the request's company scope and unit of work:
/// the caller owns the transaction, and rolls it back when the result is not a success.
/// </summary>
public sealed class AccountService
{
    private readonly CrmDbContext _db;

    private readonly IAuditWriter _audit;

    private readonly TimeProvider _time;

    public AccountService(CrmDbContext db, IAuditWriter audit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(time);
        _db = db;
        _audit = audit;
        _time = time;
    }

    /// <summary>Creates a manual account in the actor's company, with its audit row.</summary>
    public async Task<AccountCreation> CreateAsync(CompanyActor actor, AccountInput values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var input = AccountRules.Normalize(values);
        var violations = AccountRules.Validate(input);
        if (violations.Count > 0)
        {
            return new AccountInvalid(violations);
        }

        // The common case, without a database error; the unique index still decides between concurrent creates.
        if (input.Code is not null
            && await _db.FindIdByCodeAsync(actor.CompanyId, input.Code, cancellationToken).ConfigureAwait(false) is not null)
        {
            return new AccountCodeTaken();
        }

        var now = _time.GetUtcNow().ToDatabasePrecision();
        var account = new Account
        {
            CompanyId = actor.CompanyId,
            Name = input.Name!,
            Code = input.Code,
            Ice = input.Ice,
            Email = input.Email,
            Phone = input.Phone,
            City = input.City,
            CountryCode = input.CountryCode!,
            Source = AccountSource.Manual,
            CreatedAt = now,
            CreatedBy = actor.UserId,
            UpdatedAt = now,
            UpdatedBy = actor.UserId
        };
        _db.Accounts.Add(account);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: CrmDbContext.AccountCodeIndex
        })
        {
            return new AccountCodeTaken();
        }

        await _audit
            .AppendAsync(
                actor.Success(AccountAudit.CreatedAction, AccountAudit.ObjectType, account.Id, AccountAudit.Fields.Created(account)),
                cancellationToken)
            .ConfigureAwait(false);
        return new AccountCreated(account);
    }

    /// <summary>One account of the active company, or null; another company's account is not found (query filter).</summary>
    public Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.FindByIdAsync(_db.Accounts.AsNoTracking(), id, cancellationToken);

    /// <summary>A page of the active company's accounts, in alphabetical order of name, then by id.</summary>
    public Task<PageResponse<Account>> ListAsync(SearchTerm search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(page);
        var accounts = _db.Accounts.AsNoTracking();
        return page.ReadAsync(
            search.IsEmpty ? accounts : accounts.Matching(search),
            static found => found.InNameOrder(),
            cancellationToken);
    }
}
