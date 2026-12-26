using System.Reflection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Problem slugs sent by every ALIAS host: the last segment of a problem's <c>type</c> (<see cref="Problems.TypePrefix"/> +
/// slug). Part of the API contract: the web client branches on them and the OpenAPI document lists them. A product adds its
/// own in its module.
/// </summary>
public static class ProblemSlugs
{
    public const string BadRequest = "bad-request";

    public const string ValidationFailed = "validation-failed";

    public const string AntiforgeryInvalid = "antiforgery-invalid";

    public const string CompanyHeaderInvalid = "company-header-invalid";

    public const string Unauthenticated = "unauthenticated";

    public const string InvalidCredentials = "invalid-credentials";

    public const string Forbidden = "forbidden";

    public const string NotFound = "not-found";

    public const string MethodNotAllowed = "method-not-allowed";

    public const string Conflict = "conflict";

    public const string IdempotencyRequestInFlight = "idempotency-request-in-flight";

    public const string UnsupportedMediaType = "unsupported-media-type";

    public const string IdempotencyKeyReused = "idempotency-key-reused";

    public const string RateLimited = "rate-limited";

    public const string InternalError = "internal-error";
}

/// <summary>
/// Message keys sent by every ALIAS host, dotted snake_case (lead decision D-34); the client maps them to its translations.
/// A product adds its own in its module.
/// </summary>
public static class MessageKeys
{
    public const string AuthRequired = "auth.required";

    public const string AuthForbidden = "auth.forbidden";

    public const string AuthLoginFailed = "auth.login.failed";

    public const string AuthLoginInvalidRequest = "auth.login.invalid_request";

    public const string AuthAntiforgeryInvalid = "auth.antiforgery_invalid";

    public const string CompanyAccessDenied = "company.access_denied";

    public const string CompanyHeaderInvalid = "company.header_invalid";

    public const string RateLimitExceeded = "rate_limit.exceeded";

    public const string RequestUnsupportedMediaType = "request.unsupported_media_type";

    public const string ResourceNotFound = "resource.not_found";

    public const string IdempotencyKeyReused = "idempotency.key_reused";

    public const string IdempotencyInFlight = "idempotency.in_flight";

    public const string ValidationFailed = "validation.failed";

    public const string ValidationMalformedBody = "validation.malformed_body";

    public const string ValidationRequired = "validation.required";

    public const string ValidationMinLength = "validation.min_length";

    public const string ValidationMaxLength = "validation.max_length";

    public const string ValidationInvalidCharacters = "validation.invalid_characters";

    public const string ValidationEmail = "validation.email";

    public const string ValidationCountryCode = "validation.country_code";

    public const string ValidationPage = "validation.page";

    public const string ValidationPageSize = "validation.page_size";

    public const string ValidationObjectId = "validation.object_id";

    public const string ValidationIdempotencyKey = "validation.idempotency_key";
}

/// <summary>
/// The complete list of slugs and message keys, for the OpenAPI enums (T08 F3). Read from the constants above and from a
/// product's own classes, so a new constant can never be missing from the document.
/// </summary>
public static class ProblemCatalogue
{
    /// <summary>Statuses whose problems the framework may produce (status-code pages, exception handler).</summary>
    private static readonly int[] FrameworkStatuses = { 400, 401, 403, 404, 405, 409, 415, 429, 500 };

    /// <summary>Every slug of <see cref="ProblemSlugs"/> and of <paramref name="productSlugs"/>, sorted ordinally.</summary>
    public static IReadOnlyList<string> Slugs(params Type[] productSlugs) =>
        Sorted(Constants(typeof(ProblemSlugs)).Concat(productSlugs.SelectMany(Constants)));

    /// <summary>
    /// Every key of <see cref="MessageKeys"/>, of <paramref name="productKeys"/> and of the framework problems
    /// (<c>error.*</c>), sorted ordinally.
    /// </summary>
    public static IReadOnlyList<string> Keys(params Type[] productKeys) =>
        Sorted(Constants(typeof(MessageKeys))
            .Concat(productKeys.SelectMany(Constants))
            .Concat(FrameworkStatuses.Select(status => Problems.FrameworkMessageKey(Problems.SlugForStatus(status)))));

    private static List<string> Sorted(IEnumerable<string> values) =>
        values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!);
}
