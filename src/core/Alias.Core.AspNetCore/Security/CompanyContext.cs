using System.Collections.Frozen;
using Alias.Core.Identity;

namespace Alias.Core.AspNetCore.Security;

/// <summary>Request-scoped <see cref="ICompanyContext"/>, set only by <see cref="CompanyContextMiddleware"/>.</summary>
internal sealed class CompanyContext : ICompanyContext
{
    public Guid? CompanyId { get; private set; }

    public IReadOnlySet<string> Permissions { get; private set; } = FrozenSet<string>.Empty;

    public bool HasPermission(string permission) => CompanyId is not null && Permissions.Contains(permission);

    internal void Activate(Guid companyId, IEnumerable<string> permissions)
    {
        if (CompanyId is not null)
        {
            throw new InvalidOperationException("The active company is set once per request.");
        }

        CompanyId = companyId;
        Permissions = permissions.ToFrozenSet(StringComparer.Ordinal);
    }
}
