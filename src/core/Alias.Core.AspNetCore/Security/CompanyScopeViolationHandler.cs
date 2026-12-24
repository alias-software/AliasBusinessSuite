using Alias.Core.Audit;
using Alias.Core.Companies;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Maps a <see cref="CompanyScopeViolationException"/> from the SaveChanges guard, or a
/// <see cref="DbUpdateConcurrencyException"/> on a company-owned entity (its <c>CompanyId</c> concurrency token matched no
/// row: a stub carrying the active company and another company's id, F-01; or a row of the active company deleted
/// meanwhile, which is a not-found too), to 404 <c>not-found</c>, exactly like an
/// unknown id (no existence leak), and writes one <c>core.company.scope_violation</c> denial (actor, active company, the
/// entity type; never the foreign id, which the active company's auditors could read) through
/// <see cref="IAuditWriter.AppendDenialAsync"/>, so it persists although the request's transaction is rolled back.
/// A violation is a server-side bug or an attack, so it is logged as a warning (EventId 4102) with the entity type and the
/// endpoint's route pattern.
/// </summary>
internal sealed class CompanyScopeViolationHandler : IExceptionHandler
{
    public const string ScopeViolationAction = "core.company.scope_violation";

    private static readonly Action<ILogger, string?, string?, Exception?> LogViolation = LoggerMessage.Define<string?, string?>(
        LogLevel.Warning,
        new EventId(4102, "CompanyScopeViolation"),
        "Company scope violation refused ({EntityType}, route {Route}).");

    private readonly ILogger<CompanyScopeViolationHandler> _logger;

    public CompanyScopeViolationHandler(ILogger<CompanyScopeViolationHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (httpContext.Response.HasStarted || EntityTypeOf(exception) is not { } entityType)
        {
            return false;
        }

        var company = httpContext.RequestServices.GetRequiredService<ICompanyContext>();
        LogViolation(_logger, entityType, RouteOf(httpContext), null);
        await httpContext.RequestServices.GetRequiredService<IAuditWriter>()
            .AppendDenialAsync(new AuditEntry(
                ScopeViolationAction,
                AuditOutcomes.Denied,
                httpContext.User.FindUserId(),
                httpContext.User.Identity?.Name ?? AuditActors.Anonymous,
                company.CompanyId,
                ObjectType: entityType))
            .ConfigureAwait(false);
        await Problems.WriteAsync(httpContext, Problems.NotFound()).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// The route pattern of the endpoint that failed (F-11: never the request path, which the caller controls and which may
    /// carry the foreign id). The exception handler middleware clears the endpoint before handlers run; its feature keeps it.
    /// </summary>
    private static string RouteOf(HttpContext httpContext) =>
        (httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? httpContext.GetEndpoint()) is RouteEndpoint route
            ? route.RoutePattern.RawText ?? "(no pattern)"
            : "(no route)";

    /// <summary>
    /// The entity type of a company-scope violation: a guard refusal, or a concurrency failure on a company-owned entity
    /// (<c>CompanyId</c> is a concurrency token, F-01: the UPDATE or DELETE matched no row of the active company). Null for
    /// any other exception.
    /// </summary>
    private static string? EntityTypeOf(Exception exception) => exception switch
    {
        CompanyScopeViolationException violation => violation.EntityType ?? nameof(ICompanyOwned),
        DbUpdateConcurrencyException concurrency => concurrency.Entries
            .FirstOrDefault(static entry => entry.Entity is ICompanyOwned)?.Metadata.ClrType.Name,
        _ => null,
    };
}
