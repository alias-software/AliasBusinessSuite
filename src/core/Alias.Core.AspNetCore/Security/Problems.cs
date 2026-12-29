using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// One entry of a validation problem's <c>errors</c> list: the camelCase field path (or a header or query name), the
/// message key and the key's numeric parameters. Never the rejected value.
/// </summary>
public sealed record ProblemFieldError(
    string Field,
    string MessageKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, int>? Params = null)
{
    /// <summary>A <c>validation.max_length</c> error with its <c>max</c> parameter.</summary>
    public static ProblemFieldError MaxLength(string field, int max) =>
        WithParameter(field, MessageKeys.ValidationMaxLength, "max", max);

    /// <summary>A <c>validation.min_length</c> error with its <c>min</c> parameter.</summary>
    public static ProblemFieldError MinLength(string field, int min) =>
        WithParameter(field, MessageKeys.ValidationMinLength, "min", min);

    /// <summary>An error whose message has one numeric parameter.</summary>
    public static ProblemFieldError WithParameter(string field, string messageKey, string name, int value)
    {
        var parameters = new Dictionary<string, int>(StringComparer.Ordinal);
        parameters[name] = value;
        return new ProblemFieldError(field, messageKey, parameters);
    }
}

/// <summary>
/// RFC 9457 problem responses (ADR-0008): fixed English title plus a <c>messageKey</c> the client localises (fr, en, ar).
/// Never a stack trace, an exception message or a value from the request. Validation errors have one shape:
/// <c>errors: [{ field, messageKey, params? }]</c>.
/// </summary>
public static class Problems
{
    /// <summary>Prefix of every problem <c>type</c>; the client reads the last segment (slug).</summary>
    public const string TypePrefix = "/problems/";

    public static IResult Create(int status, string slug, string title, string messageKey, IReadOnlyList<ProblemFieldError>? errors = null)
    {
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal);
        extensions["messageKey"] = messageKey;
        if (errors is not null)
        {
            extensions["errors"] = errors;
        }

        return TypedResults.Problem(statusCode: status, title: title, type: TypePrefix + slug, extensions: extensions);
    }

    /// <summary>Slug for problems produced by the framework (status-code pages, exception handler), by status.</summary>
    public static string SlugForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ProblemSlugs.BadRequest,
        StatusCodes.Status401Unauthorized => ProblemSlugs.Unauthenticated,
        StatusCodes.Status403Forbidden => ProblemSlugs.Forbidden,
        StatusCodes.Status404NotFound => ProblemSlugs.NotFound,
        StatusCodes.Status405MethodNotAllowed => ProblemSlugs.MethodNotAllowed,
        StatusCodes.Status409Conflict => ProblemSlugs.Conflict,
        StatusCodes.Status415UnsupportedMediaType => ProblemSlugs.UnsupportedMediaType,
        StatusCodes.Status429TooManyRequests => ProblemSlugs.RateLimited,
        >= 500 => ProblemSlugs.InternalError,
        _ => ProblemSlugs.BadRequest,
    };

    /// <summary>Message key of a framework problem: <c>error.</c> + the slug in snake_case.</summary>
    public static string FrameworkMessageKey(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        return "error." + slug.Replace('-', '_');
    }

    public static IResult Unauthenticated() =>
        Create(StatusCodes.Status401Unauthorized, ProblemSlugs.Unauthenticated, "Authentication required.", MessageKeys.AuthRequired);

    public static IResult LoginFailed() =>
        Create(StatusCodes.Status401Unauthorized, ProblemSlugs.InvalidCredentials, "Sign-in failed.", MessageKeys.AuthLoginFailed);

    public static IResult Forbidden() =>
        Create(StatusCodes.Status403Forbidden, ProblemSlugs.Forbidden, "Access denied.", MessageKeys.AuthForbidden);

    public static IResult CompanyDenied() =>
        Create(StatusCodes.Status403Forbidden, ProblemSlugs.Forbidden, "Access to this company is denied.", MessageKeys.CompanyAccessDenied);

    public static IResult MalformedCompanyHeader() =>
        Create(StatusCodes.Status400BadRequest, ProblemSlugs.CompanyHeaderInvalid, "Invalid company header.", MessageKeys.CompanyHeaderInvalid);

    public static IResult AntiforgeryRejected() =>
        Create(StatusCodes.Status400BadRequest, ProblemSlugs.AntiforgeryInvalid, "Missing or invalid antiforgery token.", MessageKeys.AuthAntiforgeryInvalid);

    public static IResult LoginInvalid() =>
        Create(StatusCodes.Status400BadRequest, ProblemSlugs.ValidationFailed, "Invalid sign-in request.", MessageKeys.AuthLoginInvalidRequest);

    public static IResult TooManyRequests() =>
        Create(StatusCodes.Status429TooManyRequests, ProblemSlugs.RateLimited, "Too many requests.", MessageKeys.RateLimitExceeded);

    public static IResult UnsupportedMediaType() =>
        Create(StatusCodes.Status415UnsupportedMediaType, ProblemSlugs.UnsupportedMediaType, "The request body must be JSON.", MessageKeys.RequestUnsupportedMediaType);

    /// <summary>400 <c>validation-failed</c> / <c>validation.failed</c> with the field errors.</summary>
    public static IResult ValidationFailed(params ProblemFieldError[] errors) =>
        Create(StatusCodes.Status400BadRequest, ProblemSlugs.ValidationFailed, "Invalid request.", MessageKeys.ValidationFailed, errors);

    /// <summary>
    /// 400 <c>validation-failed</c> for one field whose key is also the problem's own <c>messageKey</c>: the T04 audit read
    /// API, whose top-level keys are kept (lead decision, T05).
    /// </summary>
    internal static IResult SingleFieldInvalid(string field, string messageKey) =>
        Create(
            StatusCodes.Status400BadRequest,
            ProblemSlugs.ValidationFailed,
            "Invalid request.",
            messageKey,
            new[] { new ProblemFieldError(field, messageKey) });

    /// <summary>
    /// 400 <c>validation-failed</c> for a body that is not valid JSON of the expected shape. The slug matters: the web
    /// client retries a 400 without a known slug as an antiforgery failure (T08 F3).
    /// </summary>
    public static IResult MalformedBody() =>
        Create(StatusCodes.Status400BadRequest, ProblemSlugs.ValidationFailed, "Invalid request body.", MessageKeys.ValidationMalformedBody);

    public static IResult NotFound() =>
        Create(StatusCodes.Status404NotFound, ProblemSlugs.NotFound, "Not found.", MessageKeys.ResourceNotFound);

    /// <summary>422: the idempotency key was already used for a different request.</summary>
    public static IResult IdempotencyKeyReused() =>
        Create(
            StatusCodes.Status422UnprocessableEntity,
            ProblemSlugs.IdempotencyKeyReused,
            "The idempotency key was used for a different request.",
            MessageKeys.IdempotencyKeyReused);

    /// <summary>409: the same idempotent request is still running (sent with <c>Retry-After</c>).</summary>
    public static IResult IdempotencyInFlight() =>
        Create(
            StatusCodes.Status409Conflict,
            ProblemSlugs.IdempotencyRequestInFlight,
            "The same request is still being processed.",
            MessageKeys.IdempotencyInFlight);

    public static Task WriteAsync(HttpContext context, IResult problem)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(problem);
        return problem.ExecuteAsync(context);
    }
}
