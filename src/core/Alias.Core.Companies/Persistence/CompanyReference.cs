namespace Alias.Core.Companies.Persistence;

/// <summary>
/// Key-only view of <c>core.companies</c> for modules other than Core (Connect, CRM). It lets those modules
/// declare foreign keys to the Core table without owning it: the mapping is excluded from their migrations.
/// </summary>
public sealed class CompanyReference
{
    public Guid Id { get; private set; }
}
