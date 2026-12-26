using Alias.Core.Companies;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Scoped <see cref="ICompanyScope"/> of a product host (T04 brief item 6): the scope's validated company context
/// (<see cref="ICompanyContext.CompanyId"/>, read on every call, so it follows <c>CompanyContextMiddleware</c>), or a
/// company set explicitly for a system actor in a scope without a company context (e.g. a Connect sync run).
/// </summary>
public sealed class RequestCompanyScope : ICompanyScope
{
    private readonly ICompanyContext _companyContext;

    private readonly IHttpContextAccessor _http;

    private Guid? _systemCompanyId;

    public RequestCompanyScope(ICompanyContext companyContext, IHttpContextAccessor http)
    {
        _companyContext = companyContext;
        _http = http;
    }

    public Guid? CompanyId => _companyContext.CompanyId ?? _systemCompanyId;

    /// <summary>
    /// Scopes a system actor's work to <paramref name="companyId"/>. Only outside an HTTP request (no
    /// <see cref="IHttpContextAccessor.HttpContext"/>: a user's request can never be re-scoped, not even before its company
    /// context is resolved), in a scope without an active company context, and once (code review round 2 L-4).
    /// </summary>
    public void SetForSystemActor(Guid companyId)
    {
        if (companyId == Guid.Empty)
        {
            throw new ArgumentException("The company id must not be empty.", nameof(companyId));
        }

        if (_http.HttpContext is not null)
        {
            throw new InvalidOperationException("A system actor's company scope cannot be set during an HTTP request.");
        }

        if (_companyContext.CompanyId is not null || _systemCompanyId is not null)
        {
            throw new InvalidOperationException("The company scope is already set in this scope.");
        }

        _systemCompanyId = companyId;
    }
}
