namespace Alias.Core.Companies;

/// <summary>
/// The company that company-owned writes and reads are scoped to (ADR-0004 §3, T04 brief item 6). Scoped service: the
/// host binds it to the request's <c>ICompanyContext</c> (the validated <c>X-Alias-Company</c>), and a system actor may set
/// it explicitly. Null = no scope: on host-built contexts company-owned writes are refused and filtered queries return no
/// rows (fail closed).
/// </summary>
public interface ICompanyScope
{
    /// <summary>The active company, or null when there is no scope.</summary>
    Guid? CompanyId { get; }
}
