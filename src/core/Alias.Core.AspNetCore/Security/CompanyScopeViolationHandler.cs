using Alias.Core.Audit;
using Alias.Core.Companies;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Maps a <see cref="CompanyScopeViolationException"/> from the SaveChanges guard to 404 <c>not-found</c>, exactly like an
/// unknown id (no existence leak), and writes one <c>core.company.scope_violation</c> denial (actor, active company, the
/// entity type; never the foreign id, which the active company's auditors could read) through
/// <see cref="IAuditWriter.AppendDenialAsync"/>, so it persists although the request's transaction is rolled back.
/// A violation is a server-side bug or an attack, so it is logged as a warning.
/// </summary>
internal sealed class CompanyScopeViolationHandler : IExceptionHandler
{
    public const string ScopeViolationAction = "core.company.scope_violation";

    private static readonly Action<ILogger, string?, string?, Exception?> LogViolation = LoggerMessage.Define<string?, string?>(
        LogLevel.Warning,
        new EventId(4102, "CompanyScopeViolation"),
        "Company scope violation refused before any SQL ({EntityType}, path {Path}).");

    private readonly ILogger<CompanyScopeViolationHandler> _logger;

    public CompanyScopeViolationHandler(ILogger<CompanyScopeViolationHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (exception is not CompanyScopeViolationException violation || httpContext.Response.HasStarted)
        {
            return false;
        }

        var company = httpContext.RequestServices.GetRequiredService<ICompanyContext>();
        LogViolation(_logger, violation.EntityType, httpContext.Request.Path.Value, null);
        await httpContext.RequestServices.GetRequiredService<IAuditWriter>()
            .AppendDenialAsync(new AuditEntry(
                ScopeViolationAction,
                AuditOutcomes.Denied,
                httpContext.User.FindUserId(),
                httpContext.User.Identity?.Name ?? AuditActors.Anonymous,
                company.CompanyId,
                ObjectType: violation.EntityType))
            .ConfigureAwait(false);
        await Problems.WriteAsync(httpContext, Problems.NotFound()).ConfigureAwait(false);
        return true;
    }
}
