namespace Alias.Core.Companies;

/// <summary>
/// A row owned by exactly one company (ADR-0004). The table carries <c>company_id</c> (not null, FK to
/// <c>core.companies</c>), a unique key <c>(company_id, id)</c> used by composite foreign keys, and the
/// <c>core.reject_company_id_change()</c> trigger that makes <c>company_id</c> immutable.
/// </summary>
public interface ICompanyOwned
{
    Guid Id { get; }

    Guid CompanyId { get; }
}
