using Alias.Core.Companies;
using Alias.Core.Identity;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Scoped <see cref="ICompanyScope"/> of a product host (T04 brief item 6): the scope's validated company context
/// (<see cref="ICompanyContext.CompanyId"/>, read on every call, so it follows <c>CompanyContextMiddleware</c>), or a
/// company set explicitly for a system actor in a scope without a company context (e.g. a Connect sync run).
/// </summary>
public sealed class RequestCompanyScope : ICompanyScope
{
    private readonly ICompanyContext _companyContext;

    private Guid? _systemCompanyId;

    public RequestCompanyScope(ICompanyContext companyContext)
    {
        _companyContext = companyContext;
    }

    public Guid? CompanyId => _companyContext.CompanyId ?? _systemCompanyId;

    /// <summary>
    /// Scopes a system actor's work to <paramref name="companyId"/>. Only in a scope without an active company context,
    /// and once: a user's request can never be re-scoped.
    /// </summary>
    public void SetForSystemActor(Guid companyId)
    {
        if (companyId == Guid.Empty)
        {
            throw new ArgumentException("The company id must not be empty.", nameof(companyId));
        }

        if (_companyContext.CompanyId is not null || _systemCompanyId is not null)
        {
            throw new InvalidOperationException("The company scope is already set in this scope.");
        }

        _systemCompanyId = companyId;
    }
}
