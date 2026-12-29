namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// T05 contract: what the T05 acceptance and contract tests rely on (written test-first by QA from the T05 brief, M1 §3/§4,
/// ADR-0004/0006/0008, the T03/T04/T06a/T08 handovers and the lead's decisions D-34 and of 2026-12-26). The backend
/// implements exactly this; any change is agreed with QA and written here.
/// <list type="bullet">
/// <item><b>Message keys (D-34):</b> every wire <c>messageKey</c>, field-level included, is dotted snake_case, so the
/// brief's <c>validation.minLength</c>, <c>validation.maxLength</c>, <c>validation.countryCode</c>,
/// <c>validation.pageSize</c>, <c>validation.invalidCharacters</c>, <c>validation.malformedBody</c>,
/// <c>validation.idempotencyKey</c>, <c>crm.accounts.codeDuplicate</c>, <c>idempotency.keyReused</c> and
/// <c>idempotency.inFlight</c> are written as in <see cref="FieldKeys"/> and <see cref="Problems"/>. Client translation
/// keys stay camelCase; <c>web/packages/api-client/src/contract.ts</c> maps them (<c>serverMessageKeys</c> values become
/// the snake_case wire keys).</item>
/// <item><b>Endpoints</b> (<see cref="Endpoints"/>): <c>POST</c> <see cref="Accounts"/> (policy
/// <see cref="CreatePermission"/>, antiforgery), <c>GET</c> <see cref="AccountTemplate"/> and <c>GET</c>
/// <see cref="Accounts"/> (policy <see cref="ReadPermission"/>). The company always comes from <c>ICompanyContext</c>;
/// unknown JSON members (<c>companyId</c> included) are ignored, not rejected.</item>
/// <item><b>Create:</b> 201, <c>Location</c> = exactly <see cref="AccountLocation"/> (a relative URI) and the
/// <c>Account</c> body; row <c>source = manual</c>, <c>created_by = updated_by =</c> the user, <c>created_at =
/// updated_at =</c> the DI <see cref="TimeProvider"/>'s UTC now. Values are normalised first (trim; blank optional →
/// null; <c>countryCode</c> upper-cased with the invariant culture; missing country → <see cref="DefaultCountry"/>).
/// One transaction: the account, one <see cref="CreatedAction"/> audit row (actor id = user, actor display = user name,
/// company, object type <see cref="AuditObjectType"/>, object id = account id in <c>D</c> format, outcome success,
/// correlation id = the W3C trace id, <c>changes</c> with <c>name</c> as a plain value and <c>email</c>/<c>phone</c> as
/// <c>Personal</c>, i.e. <c>{ "changed": true }</c>) and the idempotency record.</item>
/// <item><b>Account JSON</b>: exactly <see cref="AccountFields"/>; absent optionals are JSON <c>null</c> (present, not
/// omitted); times ISO-8601 with a zero offset; <c>source</c> <c>manual</c> or <c>erp</c>. No <c>createdBy</c>, no
/// <c>companyId</c>.</item>
/// <item><b>Get:</b> 200 <c>Account</c>; unknown id, another company's id → 404 <see cref="AuthContract.Problems.NotFound"/>
/// with the same body except <c>traceId</c>/<c>instance</c> (no existence leak). A non-GUID id does not match the route
/// (<c>{id:guid}</c>): 403 <c>forbidden</c> from T03's fallback policy or 404 <c>not-found</c>, never 2xx/5xx (open question
/// for the lead).</item>
/// <item><b>List:</b> <c>search</c> (trimmed, ≤ <see cref="SearchMax"/>, substring of name or code, case-insensitive,
/// <c>%</c>, <c>_</c> and <c>\</c> literal), <c>page</c> ≥ 1 (default 1), <c>pageSize</c>
/// <see cref="PageSizeMin"/>–<see cref="PageSizeMax"/> (default <see cref="DefaultPageSize"/>, echoed). Order
/// <c>name, id</c>. Response exactly <see cref="ListFields"/>; a page past the end has empty <c>items</c> and the true
/// <c>totalCount</c>. A <c>search</c> containing a control character (Unicode Cc, U+0000 included) is 400
/// <see cref="FieldKeys.InvalidCharacters"/> on <c>search</c> (QA addition from PITFALLS "refuse control characters in
/// filters": PostgreSQL rejects U+0000 in text, which would otherwise be a 500).</item>
/// <item><b>Validation errors</b> (lead decision of 2026-12-26: one shape): 400 <see cref="Problems.ValidationFailed"/>
/// with <c>errors</c> in the <b>list form</b> <c>[{ "field", "messageKey", "params"? }]</c>, camelCase field paths, at
/// most one entry per field, <c>params</c> a JSON object of numbers (<see cref="Params.Min"/>, <see cref="Params.Max"/>).
/// Rules (code points, as PostgreSQL counts <c>varchar(n)</c>): <see cref="NameMin"/>–<see cref="NameMax"/>,
/// <see cref="CodeMax"/>, ICE <c>^[0-9]{15}$</c> (ASCII digits only), <see cref="EmailMax"/> plus
/// <c>^[^@\s]+@[^@\s]+\.[^@\s]+$</c>, <see cref="PhoneMax"/>, <see cref="CityMax"/>, country in the 249 assigned ISO
/// 3166-1 alpha-2 codes (EH accepted). A control character (Unicode Cc: C0, DEL, C1) inside any text →
/// <see cref="FieldKeys.InvalidCharacters"/>. A malformed or unreadable body (invalid JSON, a member of the wrong JSON
/// type) → <see cref="Problems.MalformedBody"/> (no <c>errors</c> required).</item>
/// <item><b>Audit read API</b> (T04, lead decision 2): its 400s keep their T04 problem <c>messageKey</c>
/// (<see cref="AuditContract.Problems"/>, unchanged tests) and carry <c>errors</c> in the same list form, one entry on
/// <c>page</c>, <c>pageSize</c> or <c>objectId</c> with the T04 key. Open question for the lead: whether the top-level key
/// should also become <see cref="FieldKeys.Failed"/>.</item>
/// <item><b>Idempotency</b> (ADR-0008, brief item 5): endpoint filter, operation <see cref="CreateOperation"/>, header
/// <see cref="IdempotencyHeader"/> optional; one value of 1–<see cref="IdempotencyKeyMax"/> visible ASCII characters
/// (U+0021–U+007E), otherwise 400 <see cref="FieldKeys.IdempotencyKey"/> on field <see cref="IdempotencyHeader"/>. Scope
/// (user id, active company, operation, key) in <c>core.idempotency_records</c>; fingerprint = SHA-256 of method, route
/// template, route values and the canonical JSON body (parsed, keys sorted ordinally, no insignificant whitespace, number
/// text kept — so key order, whitespace and string escapes do not matter, <c>1.0</c> and <c>1</c> differ). Only 2xx is
/// stored (status, <c>Location</c>, body); expiry = DI <see cref="TimeProvider"/> now + <see cref="IdempotencyTtl"/>,
/// compared with the same clock. Replay = same status, <c>Location</c> and body bytes, no write, no audit row. Different
/// fingerprint → <see cref="Problems.IdempotencyKeyReused"/>, nothing written. Expired → deleted and treated as new. The
/// duplicate in flight (lock timeout <see cref="Settings.IdempotencyLockTimeout"/>, default 2 s, SQLSTATE 55P03) →
/// <see cref="Problems.IdempotencyInFlight"/> with <c>Retry-After: </c><see cref="RetryAfterSeconds"/>. Anything produced
/// before the endpoint (401, 403, antiforgery 400, company-header 400/403) stores nothing (T08 S5); a non-2xx handler
/// outcome (400, 409) rolls back and releases the key.</item>
/// <item><b>Permission guard</b> (T03 N-06): built into <c>AddAliasWebSecurity</c>/<c>UseAliasWebSecurity</c>
/// (<c>Alias.Core.AspNetCore</c>), so every product host has it: the host fails to start when an endpoint's
/// authorization metadata names a policy that is not one of the permissions passed to <c>AddAliasWebSecurity</c> (or the
/// built-in authenticated policy); the exception message names the policy.</item>
/// <item><b>OpenAPI</b> (brief item 6): <see cref="OpenApi.DocumentPath"/> is committed; the drift test regenerates it in
/// process through <see cref="OpenApi.GeneratorType"/>.<see cref="OpenApi.GeneratorMethod"/>
/// (<c>public static Task&lt;string&gt; GenerateJsonAsync(IServiceProvider services, CancellationToken ct)</c>, in
/// <c>Alias.Crm.Host</c>), normalises both (object keys sorted ordinally, LF) and fails on any difference. Local update:
/// <c>ALIAS_UPDATE_OPENAPI=1</c> (refused when <c>CI</c> is set) with the drift test filter, see
/// <see cref="OpenApi.UpdateCommand"/>. The document has schemas <see cref="OpenApi.ProblemTypeSchema"/> (string enum of
/// every slug) and <see cref="OpenApi.MessageKeySchema"/> (string enum of every key), <see cref="OpenApi.AccountSchema"/>
/// with exactly <see cref="AccountFields"/>, every <c>/api/v1</c> operation of the host, a security scheme required by
/// every operation except login (login: <c>security: []</c>), problem responses
/// (<c>application/problem+json</c>) and the <see cref="IdempotencyHeader"/> parameter on create.</item>
/// <item><b>Shared rules and country list</b> (brief items 2–3; called by reflection until the types exist):
/// <c>Alias.Crm.Accounts.AccountRules.Normalize(AccountInput) → AccountInput</c> and
/// <c>Validate(AccountInput) → IReadOnlyList&lt;AccountRuleViolation&gt;</c> with
/// <c>record AccountInput(string? Name, string? Code, string? Ice, string? Email, string? Phone, string? City, string?
/// CountryCode)</c>, <c>record AccountRuleViolation(string Field, AccountRule Rule, int? Limit)</c> and
/// <c>enum AccountRule { Required, MinLength, MaxLength, Ice, Email, CountryCode, InvalidCharacters }</c>;
/// <c>Alias.Core.Domain.CountryCodes.Assigned</c> (<c>IReadOnlyCollection&lt;string&gt;</c>) and
/// <c>IsAssigned(string?)</c>. <c>CrmAccountUpsertPort</c> keeps its reason codes and rejects a country outside the
/// list with <c>invalid:country_code:format</c>.</item>
/// </list>
/// </summary>
internal static class AccountsContract
{
    public const string Accounts = "/api/v1/crm/accounts";

    public const string AccountTemplate = "/api/v1/crm/accounts/{id}";

    public const string CreatePermission = "crm.accounts.create";

    public const string ReadPermission = "crm.accounts.read";

    /// <summary>Idempotency operation name of the create endpoint.</summary>
    public const string CreateOperation = "crm.accounts.create";

    public const string CreatedAction = "crm.account.created";

    public const string AuditObjectType = "crm.account";

    public const string IdempotencyHeader = "Idempotency-Key";

    public const int IdempotencyKeyMax = 200;

    public static readonly TimeSpan IdempotencyTtl = TimeSpan.FromHours(24);

    public const string RetryAfterSeconds = "1";

    public const string DefaultCountry = "MA";

    public const int DefaultPageSize = 25;

    public const int PageSizeMin = 1;

    public const int PageSizeMax = 100;

    public const int SearchMax = 100;

    public const int NameMin = 2;

    public const int NameMax = 200;

    public const int CodeMax = 30;

    public const int EmailMax = 254;

    public const int PhoneMax = 30;

    public const int CityMax = 100;

    /// <summary>"METHOD /route" of the endpoints T05 must map.</summary>
    public static IReadOnlyList<string> Endpoints { get; } = new[]
    {
        "POST " + Accounts,
        "GET " + Accounts,
        "GET " + AccountTemplate
    };

    /// <summary>Exactly the properties of an <c>Account</c> (T08 <c>contract.ts</c>).</summary>
    public static IReadOnlyList<string> AccountFields { get; } = new[]
    {
        "id", "name", "code", "ice", "email", "phone", "city", "countryCode", "source", "createdAt", "updatedAt"
    };

    /// <summary>Exactly the properties of a list response.</summary>
    public static IReadOnlyList<string> ListFields { get; } = new[] { "items", "page", "pageSize", "totalCount" };

    public static string Account(Guid id) => Accounts + "/" + id.ToString("D");

    public static string AccountLocation(Guid id) => Account(id);

    /// <summary>Field-level message keys (D-34 snake_case).</summary>
    public static class FieldKeys
    {
        /// <summary>Problem-level key of every accounts API validation failure.</summary>
        public const string Failed = "validation.failed";

        public const string Required = "validation.required";

        public const string MinLength = "validation.min_length";

        public const string MaxLength = "validation.max_length";

        public const string Ice = "validation.ice";

        public const string Email = "validation.email";

        public const string CountryCode = "validation.country_code";

        public const string InvalidCharacters = "validation.invalid_characters";

        public const string PageSize = "validation.page_size";

        public const string Page = "validation.page";

        public const string IdempotencyKey = "validation.idempotency_key";

        public const string CodeDuplicate = "crm.accounts.code_duplicate";

        public static IReadOnlyList<string> All { get; } = new[]
        {
            Failed, Required, MinLength, MaxLength, Ice, Email, CountryCode, InvalidCharacters, PageSize, Page, IdempotencyKey,
            CodeDuplicate
        };
    }

    /// <summary>Names inside a field error's <c>params</c> object.</summary>
    public static class Params
    {
        public const string Min = "min";

        public const string Max = "max";
    }

    /// <summary>Problem types added by T05 (same shape as <see cref="AuthContract.Problems"/>).</summary>
    public static class Problems
    {
        /// <summary>400 one or more field errors (list form).</summary>
        public static readonly AuthContract.ProblemType ValidationFailed = new(400, "validation-failed", FieldKeys.Failed);

        /// <summary>400 malformed or unreadable JSON body.</summary>
        public static readonly AuthContract.ProblemType MalformedBody = new(400, "validation-failed", "validation.malformed_body");

        /// <summary>409 code already used in the active company; also a field error on <c>code</c>.</summary>
        public static readonly AuthContract.ProblemType DuplicateCode = new(409, "duplicate-code", FieldKeys.CodeDuplicate);

        /// <summary>422 same key and scope, different request fingerprint.</summary>
        public static readonly AuthContract.ProblemType IdempotencyKeyReused = new(422, "idempotency-key-reused", "idempotency.key_reused");

        /// <summary>409 the same key is still in flight in another transaction; with <c>Retry-After</c>.</summary>
        public static readonly AuthContract.ProblemType IdempotencyInFlight = new(409, "idempotency-request-in-flight", "idempotency.in_flight");

        /// <summary>Every problem type T05 adds.</summary>
        public static IReadOnlyList<AuthContract.ProblemType> All { get; } = new[]
        {
            ValidationFailed, MalformedBody, DuplicateCode, IdempotencyKeyReused, IdempotencyInFlight
        };
    }

    /// <summary>Host configuration keys added by T05.</summary>
    public static class Settings
    {
        /// <summary><c>SET LOCAL lock_timeout</c> of the idempotency insert, a <see cref="TimeSpan"/> string [00:00:02].</summary>
        public const string IdempotencyLockTimeout = "Alias:Idempotency:LockTimeout";
    }

    /// <summary>OpenAPI document (brief item 6).</summary>
    public static class OpenApi
    {
        public const string DocumentPath = "openapi/crm.v1.json";

        public const string ProblemTypeSchema = "AliasProblemType";

        public const string MessageKeySchema = "AliasMessageKey";

        public const string AccountSchema = "Account";

        /// <summary>Type (in <c>Alias.Crm.Host</c>) that generates the document in process.</summary>
        public const string GeneratorType = "Alias.Crm.Host.OpenApi.CrmOpenApiDocument";

        public const string GeneratorMethod = "GenerateJsonAsync";

        /// <summary>Environment variable that makes the drift test rewrite the committed document (local use only).</summary>
        public const string UpdateVariable = "ALIAS_UPDATE_OPENAPI";

        public const string UpdateCommand =
            "ALIAS_UPDATE_OPENAPI=1 dotnet test --project tests/Alias.Crm.IntegrationTests -c Release -- "
            + "--filter-method \"*OpenApiDocumentHasNoDrift\"";
    }

    /// <summary>Every problem slug the host may send (T03, framework, T04, T05): the <c>AliasProblemType</c> enum covers them.</summary>
    public static IReadOnlyList<string> AllProblemSlugs() =>
        AllProblemTypes().Select(p => p.Slug).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Every message key the host may send (problem and field level): the <c>AliasMessageKey</c> enum covers them.</summary>
    public static IReadOnlyList<string> AllMessageKeys() =>
        AllProblemTypes().Select(p => p.MessageKey).Concat(FieldKeys.All).Distinct(StringComparer.Ordinal).ToList();

    private static IEnumerable<AuthContract.ProblemType> AllProblemTypes() =>
        new[]
        {
            AuthContract.Problems.LoginFailed,
            AuthContract.Problems.LoginInvalid,
            AuthContract.Problems.UnsupportedMediaType,
            AuthContract.Problems.Unauthenticated,
            AuthContract.Problems.Forbidden,
            AuthContract.Problems.CompanyDenied,
            AuthContract.Problems.CompanyHeaderInvalid,
            AuthContract.Problems.AntiforgeryInvalid,
            AuthContract.Problems.RateLimited,
            AuthContract.Problems.NotFound,
            AuditContract.Problems.PageSizeInvalid,
            AuditContract.Problems.PageInvalid,
            AuditContract.Problems.ObjectIdInvalid
        }
        .Concat(AuthContract.Problems.Framework)
        .Concat(Problems.All);
}
