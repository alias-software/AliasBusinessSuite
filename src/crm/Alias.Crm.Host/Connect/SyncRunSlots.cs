using Alias.Core.AspNetCore.Security;
using Alias.Core.Identity;
using Microsoft.Extensions.Options;

namespace Alias.Crm.Host.Connect;

/// <summary>
/// Limits the sync starts in progress, per company and for the whole host (T06b review CR-1 / SEC-1). A start holds one
/// pooled connection and needs a second one; without a limit, enough simultaneous starts would leave the application none.
/// Nothing queues: a start without a slot is refused at once.
/// </summary>
internal sealed class SyncRunSlots
{
    private static readonly Action<ILogger, string, Exception?> LogRefused = LoggerMessage.Define<string>(
        LogLevel.Warning, new EventId(6101, "ConnectStartLimitReached"), "A sync start was refused: the {Limit} limit is reached.");

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, int> _byCompany = new();
    private readonly int _perHost;
    private readonly int _perCompany;
    private readonly ILogger<SyncRunSlots> _logger;
    private int _taken;

    public SyncRunSlots(IOptions<SyncRunHostOptions> options, ILogger<SyncRunSlots> logger)
    {
        _perHost = options.Value.MaxConcurrent;
        _perCompany = options.Value.MaxConcurrentPerCompany;
        _logger = logger;
    }

    /// <summary>
    /// Endpoint filter: runs after authentication, permission and antiforgery, and must be added before
    /// <c>WithIdempotentWrite</c>, so that a refused start opens no transaction and stores nothing. The company is the validated
    /// active one. The answer is the same whichever limit was reached: it says nothing about other companies.
    /// </summary>
    public static async ValueTask<object?> FilterAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.RequestServices.GetRequiredService<ICompanyContext>().CompanyId is not { } companyId)
        {
            return Problems.Forbidden();
        }

        var slots = http.RequestServices.GetRequiredService<SyncRunSlots>();
        if (!slots.TryTake(companyId))
        {
            return ConnectProblems.SyncUnavailable(http);
        }

        try
        {
            return await next(context).ConfigureAwait(false);
        }
        finally
        {
            slots.Release(companyId);
        }
    }

    private bool TryTake(Guid companyId)
    {
        string limit;
        lock (_gate)
        {
            var own = _byCompany.GetValueOrDefault(companyId);
            if (own < _perCompany && _taken < _perHost)
            {
                _byCompany[companyId] = own + 1;
                _taken++;
                return true;
            }

            limit = own >= _perCompany ? "company" : "host";
        }

        LogRefused(_logger, limit, null);
        return false;
    }

    private void Release(Guid companyId)
    {
        lock (_gate)
        {
            _taken--;
            if (--_byCompany[companyId] == 0)
            {
                _byCompany.Remove(companyId);
            }
        }
    }
}
