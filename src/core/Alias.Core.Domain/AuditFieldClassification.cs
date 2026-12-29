namespace Alias.Core.Domain;

/// <summary>
/// How the values of a field may be kept in the audit trail (ADR-0006). Declared once per field of an entity
/// (<c>Alias.Core.Audit.AuditFields</c>) and given with every audited change: there is no default. It lives here because the
/// Connect abstractions, which reference only this assembly, carry it too.
/// </summary>
public enum AuditFieldClassification
{
    /// <summary>Stored in clear (before and after).</summary>
    Plain,

    /// <summary>Personal data: stored as <c>{ "changed": true }</c> without values (interim rule, T04 item 8).</summary>
    Personal,

    /// <summary>Secret: always <c>"[redacted]"</c>; the value never reaches the row.</summary>
    Secret,
}
