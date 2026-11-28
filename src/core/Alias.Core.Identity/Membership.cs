using Alias.Core.Companies;

namespace Alias.Core.Identity;

/// <summary>A user's access to one company (ADR-0004). Roles are attached per membership.</summary>
public sealed class Membership : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
