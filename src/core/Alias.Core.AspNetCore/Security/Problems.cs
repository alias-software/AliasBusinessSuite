using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// RFC 9457 problem responses of the security layer (ADR-0008): fixed English title plus a <c>messageKey</c> the client
/// localises (fr, en, ar). Never a stack trace, an exception message or a value from the request.
/// </summary>
internal static class Problems
{
    public static IResult Create(int status, string title, string messageKey) =>
        TypedResults.Problem(
            statusCode: status,
            title: title,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["messageKey"] = messageKey });

    public static IResult Unauthenticated() =>
        Create(StatusCodes.Status401Unauthorized, "Authentication required.", "auth.required");

    public static IResult LoginFailed() =>
        Create(StatusCodes.Status401Unauthorized, "Sign-in failed.", "auth.login.failed");

    public static IResult Forbidden() =>
        Create(StatusCodes.Status403Forbidden, "Access denied.", "auth.forbidden");

    public static IResult CompanyDenied() =>
        Create(StatusCodes.Status403Forbidden, "Access to this company is denied.", "company.access_denied");

    public static IResult MalformedCompanyHeader() =>
        Create(StatusCodes.Status400BadRequest, "Invalid company header.", "company.header_invalid");

    public static IResult AntiforgeryRejected() =>
        Create(StatusCodes.Status400BadRequest, "Missing or invalid antiforgery token.", "auth.antiforgery_invalid");

    public static IResult LoginInvalid() =>
        Create(StatusCodes.Status400BadRequest, "User name and password are required.", "auth.login.invalid_request");

    public static IResult TooManyRequests() =>
        Create(StatusCodes.Status429TooManyRequests, "Too many requests.", "rate_limit.exceeded");

    public static IResult NotFound() =>
        Create(StatusCodes.Status404NotFound, "Not found.", "resource.not_found");

    public static Task WriteAsync(HttpContext context, IResult problem)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(problem);
        return problem.ExecuteAsync(context);
    }
}
