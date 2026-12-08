using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Antiforgery on every request except GET, HEAD, OPTIONS and TRACE (ADR-0005, AT-M1-09). The built-in antiforgery
/// middleware validates only form-bound endpoints, so JSON APIs need this check. Runs after authorization (an
/// unauthenticated request gets 401 first) and before the endpoint: a missing, invalid or foreign-session token (cookie
/// token + <see cref="AliasSession.AntiforgeryHeaderName"/>, bound to the signed-in user) → 400, no state change, audited
/// denial. The only exemption is an endpoint that declares <c>DisableAntiforgery()</c> (login: no session exists yet to
/// bind a token to; protected by rate limits and lockout instead).
/// </summary>
internal sealed class AntiforgeryValidationMiddleware
{
    private readonly RequestDelegate _next;

    public AntiforgeryValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery, IAuditWriter audit, ICompanyContext company)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null
            || IsSafe(context.Request.Method)
            || endpoint.Metadata.GetMetadata<IAntiforgeryMetadata>() is { RequiresValidation: false })
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (!await antiforgery.IsRequestValidAsync(context).ConfigureAwait(false))
        {
            using var auditTimeout = AuditTimeouts.ForDenial();
            await audit.AppendAsync(
                    new AuditEntry(
                        AuditActions.AntiforgeryRejected,
                        AuditOutcomes.Denied,
                        context.User.FindUserId(),
                        context.User.Identity?.Name ?? AuditActors.Anonymous,
                        company.CompanyId,
                        ObjectType: "endpoint",
                        ObjectId: endpoint.DisplayName),
                    auditTimeout.Token)
                .ConfigureAwait(false);
            await Problems.WriteAsync(context, Problems.AntiforgeryRejected()).ConfigureAwait(false);
            return;
        }

        await _next(context).ConfigureAwait(false);
    }

    /// <summary>Allow-list (review S-06): only GET, HEAD, OPTIONS and TRACE skip validation; every other method is checked.</summary>
    internal static bool IsSafe(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
}
