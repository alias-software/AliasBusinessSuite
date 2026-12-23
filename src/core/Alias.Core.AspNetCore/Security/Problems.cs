using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// RFC 9457 problem responses of the security layer (ADR-0008): fixed English title plus a <c>messageKey</c> the client
/// localises (fr, en, ar). Never a stack trace, an exception message or a value from the request.
/// </summary>
internal static class Problems
{
    /// <summary>Prefix of every problem <c>type</c>; the client reads the last segment (slug).</summary>
    public const string TypePrefix = "/problems/";

    public static IResult Create(int status, string slug, string title, string messageKey) =>
        TypedResults.Problem(
            statusCode: status,
            title: title,
            type: TypePrefix + slug,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["messageKey"] = messageKey });

    /// <summary>Slug for problems produced by the framework (status-code pages, exception handler), by status.</summary>
    public static string SlugForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "bad-request",
        StatusCodes.Status401Unauthorized => "unauthenticated",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not-found",
        StatusCodes.Status405MethodNotAllowed => "method-not-allowed",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status415UnsupportedMediaType => "unsupported-media-type",
        StatusCodes.Status429TooManyRequests => "rate-limited",
        >= 500 => "internal-error",
        _ => "bad-request",
    };

    public static IResult Unauthenticated() =>
        Create(StatusCodes.Status401Unauthorized, "unauthenticated", "Authentication required.", "auth.required");

    public static IResult LoginFailed() =>
        Create(StatusCodes.Status401Unauthorized, "invalid-credentials", "Sign-in failed.", "auth.login.failed");

    public static IResult Forbidden() =>
        Create(StatusCodes.Status403Forbidden, "forbidden", "Access denied.", "auth.forbidden");

    public static IResult CompanyDenied() =>
        Create(StatusCodes.Status403Forbidden, "forbidden", "Access to this company is denied.", "company.access_denied");

    public static IResult MalformedCompanyHeader() =>
        Create(StatusCodes.Status400BadRequest, "company-header-invalid", "Invalid company header.", "company.header_invalid");

    public static IResult AntiforgeryRejected() =>
        Create(StatusCodes.Status400BadRequest, "antiforgery-invalid", "Missing or invalid antiforgery token.", "auth.antiforgery_invalid");

    public static IResult LoginInvalid() =>
        Create(StatusCodes.Status400BadRequest, "validation-failed", "Invalid sign-in request.", "auth.login.invalid_request");

    public static IResult TooManyRequests() =>
        Create(StatusCodes.Status429TooManyRequests, "rate-limited", "Too many requests.", "rate_limit.exceeded");

    public static IResult UnsupportedMediaType() =>
        Create(StatusCodes.Status415UnsupportedMediaType, "unsupported-media-type", "The request body must be JSON.", "request.unsupported_media_type");

    /// <summary>400 <c>validation-failed</c> for one request field (ADR-0008: field path plus message key).</summary>
    public static IResult ValidationFailed(string field, string messageKey)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        errors[field] = new[] { messageKey };
        return TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Invalid request.",
            type: TypePrefix + "validation-failed",
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["messageKey"] = messageKey,
                ["errors"] = errors,
            });
    }

    public static IResult NotFound() =>
        Create(StatusCodes.Status404NotFound, "not-found", "Not found.", "resource.not_found");

    public static Task WriteAsync(HttpContext context, IResult problem)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(problem);
        return problem.ExecuteAsync(context);
    }
}
