namespace Alias.Core.Audit;

/// <summary>
/// How an audited field is stored in <c>changes</c> (ADR-0006, T04 brief items 3 and 8). T04 type added test-first by
/// QA (no behaviour): the audit service applies the rules.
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

/// <summary>One field change passed by the caller; the audit service redacts and serialises it (T04 brief item 3).</summary>
/// <param name="Field">Field name as written in <c>changes</c> (e.g. <c>name</c>, <c>email</c>).</param>
/// <param name="Before">Value before the change (null for a creation).</param>
/// <param name="After">Value after the change (null for a deletion).</param>
/// <param name="Classification">Storage rule for the values.</param>
public sealed record AuditFieldChange(
    string Field,
    object? Before,
    object? After,
    AuditFieldClassification Classification = AuditFieldClassification.Plain);
