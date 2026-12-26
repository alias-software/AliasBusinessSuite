using System.Text.Json.Serialization;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Core.Identity;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Crm.Accounts;

/// <summary>
/// Body of <c>POST /crm/accounts</c>. There is no company: it comes from the company context, and a <c>companyId</c> member
/// is ignored like any other unknown member.
/// </summary>
public sealed record CreateAccountRequest(
    string? Name,
    string? Code = null,
    string? Ice = null,
    string? Email = null,
    string? Phone = null,
    string? City = null,
    string? CountryCode = null)
{
    /// <summary>Prints no value: e-mail and phone are personal data and must not reach a log line.</summary>
    public override string ToString() => "CreateAccountRequest { [redacted] }";
}

/// <summary>An account as the API returns it: no company id and no author (M1 §3).</summary>
public sealed record AccountResponse(
    Guid Id,
    string Name,
    string? Code,
    string? Ice,
    string? Email,
    string? Phone,
    string? City,
    string CountryCode,
    [property: JsonConverter(typeof(JsonStringEnumConverter<AccountSource>))] AccountSource Source,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Prints the id only: the other values may be personal data.</summary>
    public override string ToString() => $"AccountResponse {{ Id = {Id} }}";
}

/// <summary>A page of accounts (ADR-0008 page/size pagination).</summary>
public sealed record AccountPage(IReadOnlyList<AccountResponse> Items, int Page, int PageSize, int TotalCount);

/// <summary>Accounts API (M1 §4, T05): <c>POST</c> and <c>GET crm/accounts</c>, <c>GET crm/accounts/{id}</c>.</summary>
public static class AccountEndpoints
{
    /// <summary>Idempotency operation of the create endpoint.</summary>
    public const string CreateOperation = "crm.accounts.create";

    public const string CreatedAction = "crm.account.created";

    public const string AuditObjectType = "crm.account";

    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public const int SearchMax = 100;

    /// <summary>Under the host's <c>/api/v1</c> group.</summary>
    private const string Route = "/crm/accounts";

    private const string GetEndpointName = "getAccount";

    public static IEndpointRouteBuilder MapCrmAccountEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost(Route, CreateAsync)
            .RequireAuthorization(CrmPermissions.AccountsCreate)
            .WithJsonBody<CreateAccountRequest>()
            .WithIdempotentWrite(CreateOperation)
            .WithName("createAccount")
            .WithTags("Accounts")
            .Produces<AccountResponse>(StatusCodes.Status201Created);
        api.MapGet(Route, ListAsync)
            .RequireAuthorization(CrmPermissions.AccountsRead)
            .WithName("listAccounts")
            .WithTags("Accounts")
            .WithMetadata(
                new QueryParameterMetadata("search", false, "Substring of the name or code, case-insensitive.") { Maximum = SearchMax },
                new QueryParameterMetadata("page", true, "Page number, from 1.") { Minimum = 1, Default = 1 },
                new QueryParameterMetadata("pageSize", true, "Accounts per page.") { Minimum = 1, Maximum = MaxPageSize, Default = DefaultPageSize })
            .Produces<AccountPage>();
        api.MapGet(Route + "/{id:guid}", GetAsync)
            .RequireAuthorization(CrmPermissions.AccountsRead)
            .WithName(GetEndpointName)
            .WithTags("Accounts")
            .Produces<AccountResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    /// <summary>
    /// Creates a manual account in the active company. Runs in the transaction of <c>WithIdempotentWrite</c>, which commits
    /// the account, its audit row and the idempotency record together, or none of them.
    /// </summary>
    internal static async Task<IResult> CreateAsync(
        HttpContext http,
        ICompanyContext company,
        CrmDbContext db,
        IAuditWriter audit,
        TimeProvider time,
        LinkGenerator links)
    {
        var cancellationToken = http.RequestAborted;
        if (company.CompanyId is not { } companyId || http.User.FindUserId() is not { } userId)
        {
            return Problems.Forbidden();
        }

        var body = JsonRequestBody.Of<CreateAccountRequest>(http);
        var input = AccountRules.Normalize(
            new AccountInput(body.Name, body.Code, body.Ice, body.Email, body.Phone, body.City, body.CountryCode));
        var violations = AccountRules.Validate(input);
        if (violations.Count > 0)
        {
            return Problems.ValidationFailed(violations.Select(ToFieldError).ToArray());
        }

        // The common case, without a database error; the unique index still decides between concurrent creates.
        if (input.Code is not null
            && await db.Accounts.WithCode(companyId, input.Code).AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return CrmProblems.DuplicateCode();
        }

        var now = ToDatabasePrecision(time.GetUtcNow());
        var account = new Account
        {
            CompanyId = companyId,
            Name = input.Name!,
            Code = input.Code,
            Ice = input.Ice,
            Email = input.Email,
            Phone = input.Phone,
            City = input.City,
            CountryCode = input.CountryCode!,
            Source = AccountSource.Manual,
            CreatedAt = now,
            CreatedBy = userId,
            UpdatedAt = now,
            UpdatedBy = userId
        };
        db.Accounts.Add(account);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: CrmDbContext.AccountCodeIndex
        })
        {
            return CrmProblems.DuplicateCode();
        }

        await audit.AppendAsync(
                new AuditEntry(
                    CreatedAction,
                    AuditOutcomes.Success,
                    userId,
                    http.User.Identity?.Name ?? userId.ToString("D"),
                    companyId,
                    AuditObjectType,
                    account.Id.ToString("D"),
                    Changes: CreatedChanges(account)),
                cancellationToken)
            .ConfigureAwait(false);

        var location = links.GetPathByName(http, GetEndpointName, new RouteValueDictionary { { "id", account.Id } })
            ?? throw new InvalidOperationException("No route for " + GetEndpointName + ".");
        return TypedResults.Created(location, ToResponse(account));
    }

    /// <summary>One account of the active company; another company's id is the same 404 as an unknown one (query filter).</summary>
    internal static async Task<IResult> GetAsync(Guid id, HttpContext http, CrmDbContext db)
    {
        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == id, http.RequestAborted)
            .ConfigureAwait(false);
        return account is null ? Problems.NotFound() : TypedResults.Ok(ToResponse(account));
    }

    /// <summary>The active company's accounts ordered by name then id, optionally filtered by <c>search</c>.</summary>
    internal static async Task<IResult> ListAsync(HttpContext http, CrmDbContext db)
    {
        var cancellationToken = http.RequestAborted;
        var query = http.Request.Query;
        var errors = new List<ProblemFieldError>();
        if (!QueryValues.TryReadInt(query, "page", 1, out var page) || page < 1)
        {
            errors.Add(new ProblemFieldError("page", MessageKeys.ValidationPage));
        }

        if (!QueryValues.TryReadInt(query, "pageSize", DefaultPageSize, out var pageSize) || pageSize < 1 || pageSize > MaxPageSize)
        {
            errors.Add(new ProblemFieldError("pageSize", MessageKeys.ValidationPageSize));
        }

        var typed = query["search"].ToString().Trim();
        var search = UnicodeText.ToNfc(typed, SearchMax);
        if (AccountRules.HasInvalidNameCharacter(search))
        {
            errors.Add(new ProblemFieldError("search", MessageKeys.ValidationInvalidCharacters));
        }
        else if (UnicodeText.CountCodePoints(search) > SearchMax)
        {
            errors.Add(ProblemFieldError.MaxLength("search", SearchMax));
        }

        if (errors.Count > 0)
        {
            return Problems.ValidationFailed(errors.ToArray());
        }

        var accounts = db.Accounts.AsNoTracking();
        if (search.Length > 0)
        {
            accounts = Matching(accounts, typed, search);
        }

        var totalCount = await accounts.CountAsync(cancellationToken).ConfigureAwait(false);

        // 64-bit: a very large page number is just a page past the end, not an overflow.
        var offset = (page - 1L) * pageSize;
        var rows = offset >= totalCount
            ? new List<Account>()
            : await accounts
                .OrderBy(a => a.Name)
                .ThenBy(a => a.Id)
                .Skip((int)offset)
                .Take(pageSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        return TypedResults.Ok(new AccountPage(rows.Select(ToResponse).ToList(), page, pageSize, totalCount));
    }

    private const string LikeEscape = "\\";

    /// <summary>
    /// The accounts whose name or code contains the text. Codes are stored in NFC (D-40), names as typed: a name is also
    /// searched with the text as typed when that is not in NFC.
    /// </summary>
    internal static IQueryable<Account> Matching(IQueryable<Account> accounts, string typed, string nfc)
    {
        var pattern = "%" + EscapeLike(nfc) + "%";
        if (string.Equals(typed, nfc, StringComparison.Ordinal))
        {
            return accounts.Where(a =>
                EF.Functions.ILike(a.Name, pattern, LikeEscape) || (a.Code != null && EF.Functions.ILike(a.Code, pattern, LikeEscape)));
        }

        var typedPattern = "%" + EscapeLike(typed) + "%";
        return accounts.Where(a =>
            EF.Functions.ILike(a.Name, pattern, LikeEscape)
            || EF.Functions.ILike(a.Name, typedPattern, LikeEscape)
            || (a.Code != null && EF.Functions.ILike(a.Code, pattern, LikeEscape)));
    }

    /// <summary>Makes the LIKE wildcards of a user's text literal (the escape character first).</summary>
    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>PostgreSQL stores microseconds: without this the create response and a later read would differ.</summary>
    private static DateTimeOffset ToDatabasePrecision(DateTimeOffset time) =>
        time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));

    private static AccountResponse ToResponse(Account account) =>
        new(
            account.Id,
            account.Name,
            account.Code,
            account.Ice,
            account.Email,
            account.Phone,
            account.City,
            account.CountryCode,
            account.Source,
            account.CreatedAt.ToUniversalTime(),
            account.UpdatedAt.ToUniversalTime());

    /// <summary>The set fields, named after their columns as in the Connect port; e-mail and phone are personal data.</summary>
    private static List<AuditFieldChange> CreatedChanges(Account account)
    {
        var changes = new List<AuditFieldChange>
        {
            new("name", null, account.Name),
            new("code", null, account.Code),
            new("ice", null, account.Ice),
            new("email", null, account.Email, AuditFieldClassification.Personal),
            new("phone", null, account.Phone, AuditFieldClassification.Personal),
            new("city", null, account.City),
            new("country_code", null, account.CountryCode)
        };
        changes.RemoveAll(static change => change.After is null);
        return changes;
    }

    private static ProblemFieldError ToFieldError(AccountRuleViolation violation) => violation.Rule switch
    {
        AccountRule.Required => new ProblemFieldError(violation.Field, MessageKeys.ValidationRequired),
        AccountRule.MinLength => ProblemFieldError.MinLength(violation.Field, violation.Limit!.Value),
        AccountRule.MaxLength => ProblemFieldError.MaxLength(violation.Field, violation.Limit!.Value),
        AccountRule.Ice => new ProblemFieldError(violation.Field, CrmMessageKeys.ValidationIce),
        AccountRule.Email => new ProblemFieldError(violation.Field, MessageKeys.ValidationEmail),
        AccountRule.CountryCode => new ProblemFieldError(violation.Field, MessageKeys.ValidationCountryCode),
        AccountRule.InvalidCharacters => new ProblemFieldError(violation.Field, MessageKeys.ValidationInvalidCharacters),
        _ => throw new ArgumentOutOfRangeException(nameof(violation)),
    };
}
