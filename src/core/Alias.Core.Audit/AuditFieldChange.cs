using System.Text;
using Alias.Core.Domain;

namespace Alias.Core.Audit;

/// <summary>
/// One field change passed by the caller; the audit service redacts and serialises it (T04 brief item 3). The
/// classification has no default (review gate #2, G2-04): a caller that forgets it does not compile. Its
/// <see cref="object.ToString"/> prints the field name and classification only, never <c>Before</c> or <c>After</c>, so a
/// log line or an exception message cannot leak a secret or personal value (security review round 2 F-05).
/// </summary>
/// <param name="Field">Field name as written in <c>changes</c> (e.g. <c>name</c>, <c>email</c>).</param>
/// <param name="Before">Value before the change (null for a creation).</param>
/// <param name="After">Value after the change (null for a deletion).</param>
/// <param name="Classification">Storage rule for the values.</param>
public sealed record AuditFieldChange(
    string Field,
    object? Before,
    object? After,
    AuditFieldClassification Classification)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Field = ").Append(Field).Append(", Classification = ").Append(Classification);
        return true;
    }
}
