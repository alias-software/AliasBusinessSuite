namespace Alias.Core.Companies;

/// <summary>
/// The company that company-owned writes and reads are scoped to (ADR-0004 §3, T04 brief item 6). The host binds it to the
/// request's <c>ICompanyContext</c>; it can be set explicitly for a system actor. Null = no scope: company-owned writes are
/// refused and filtered queries return no rows (fail closed).
/// T04 interface added test-first by QA (no behaviour, not registered yet); the backend implements and registers it.
/// </summary>
public interface ICompanyScope
{
    /// <summary>The active company, or null when there is no scope.</summary>
    Guid? CompanyId { get; }
}
