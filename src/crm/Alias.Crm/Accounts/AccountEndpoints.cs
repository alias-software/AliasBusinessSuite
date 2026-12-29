using System.Text.Json.Serialization;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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

/// <summary>Accounts API (M1 §4, T05): <c>POST</c> and <c>GET crm/accounts</c>, <c>GET crm/accounts/{id}</c>.</summary>
public static class AccountEndpoints
{
    /// <summary>Idempotency operation of the create endpoint.</summary>
    public const string CreateOperation = "crm.accounts.create";

    public const int DefaultPageSize = ListPaging.DefaultPageSize;

    /// <summary>Under the host's <c>/api/v1</c> group.</summary>
    private const string Route = "/crm/accounts";

    private const string GetEndpointName = "getAccount";

    /// <summary>No largest page: a limit would change the published contract.</summary>
    private static readonly ListPaging Paging = new("Accounts", DefaultPageSize, int.MaxValue);

    private static readonly RuleMessages<AccountRule> Messages = new(
        new RuleMessage<AccountRule>(AccountRule.Required, MessageKeys.ValidationRequired),
        new RuleMessage<AccountRule>(AccountRule.MinLength, MessageKeys.ValidationMinLength, "min"),
        new RuleMessage<AccountRule>(AccountRule.MaxLength, MessageKeys.ValidationMaxLength, "max"),
        new RuleMessage<AccountRule>(AccountRule.Ice, CrmMessageKeys.ValidationIce),
        new RuleMessage<AccountRule>(AccountRule.Email, MessageKeys.ValidationEmail),
        new RuleMessage<AccountRule>(AccountRule.CountryCode, MessageKeys.ValidationCountryCode),
        new RuleMessage<AccountRule>(AccountRule.InvalidCharacters, MessageKeys.ValidationInvalidCharacters));

    public static IEndpointRouteBuilder MapCrmAccountEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost(Route, CreateAsync)
            .RequireAuthorization(CrmPermissions.AccountsCreate)
            .WithJsonBody<CreateAccountRequest>()
            .WithIdempotentWrite(CreateOperation)
            .WithAuditAction(AccountAudit.CreatedAction)
            .WithName("createAccount")
            .WithTags("Accounts")
            .Produces<AccountResponse>(StatusCodes.Status201Created);
        api.MapGet(Route, ListAsync)
            .RequireAuthorization(CrmPermissions.AccountsRead)
            .WithName("listAccounts")
            .WithTags("Accounts")
            .WithMetadata(
                SearchTerm.Parameter("Substring of the name or code, case-insensitive."),
                Paging.PageParameter,
                Paging.PageSizeParameter)
            .Produces<PageResponse<AccountResponse>>();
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
    internal static async Task<IResult> CreateAsync(HttpContext http, AccountService accounts, LinkGenerator links)
    {
        if (http.FindCompanyActor() is not { } actor)
        {
            return Problems.Forbidden();
        }

        var body = JsonRequestBody.Of<CreateAccountRequest>(http);
        var values = new AccountInput(body.Name, body.Code, body.Ice, body.Email, body.Phone, body.City, body.CountryCode);
        switch (await accounts.CreateAsync(actor, values, http.RequestAborted).ConfigureAwait(false))
        {
            case AccountCreated created:
                var location = links.GetPathByName(http, GetEndpointName, new RouteValueDictionary { { "id", created.Account.Id } })
                    ?? throw new InvalidOperationException("No route for " + GetEndpointName + ".");
                return TypedResults.Created(location, ToResponse(created.Account));
            case AccountInvalid invalid:
                return Problems.ValidationFailed(Messages.ToErrors(invalid.Violations));
            case AccountCodeTaken:
                return CrmProblems.DuplicateCode();
            default:
                throw new InvalidOperationException("Unknown account creation result.");
        }
    }

    /// <summary>One account of the active company; another company's id is the same 404 as an unknown one.</summary>
    internal static async Task<IResult> GetAsync(Guid id, HttpContext http, AccountService accounts)
    {
        var account = await accounts.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
        return account is null ? Problems.NotFound() : TypedResults.Ok(ToResponse(account));
    }

    /// <summary>The active company's accounts, optionally filtered by <c>search</c>.</summary>
    internal static async Task<IResult> ListAsync(HttpContext http, AccountService accounts)
    {
        var errors = new List<ProblemFieldError>();
        var request = Paging.Read(http.Request.Query, errors);
        var search = SearchTerm.Read(http.Request.Query, errors);
        if (errors.Count > 0)
        {
            return Problems.ValidationFailed(errors.ToArray());
        }

        var page = await accounts.ListAsync(search, request, http.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(page.Map(ToResponse));
    }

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
}
