namespace Alias.Core.Companies;

/// <summary>
/// Thrown by the SaveChanges company guard (ADR-0004 §3, T04 brief item 6) before any SQL is sent, when a company-owned
/// entity is written without a scope, with an empty or foreign <c>CompanyId</c>, or with a modified <c>CompanyId</c>. The
/// host maps it to 404 <c>not-found</c> (no existence leak) plus one audited denial <c>core.company.scope_violation</c>.
/// The message names the entity type and the rule, never an id or a company.
/// </summary>
public sealed class CompanyScopeViolationException : Exception
{
    public CompanyScopeViolationException()
    {
    }

    public CompanyScopeViolationException(string message)
        : base(message)
    {
    }

    public CompanyScopeViolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>CLR name of the refused entity type (no namespace), when known.</summary>
    public string? EntityType { get; init; }
}
