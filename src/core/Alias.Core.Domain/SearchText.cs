using System.Globalization;
using System.Text;

namespace Alias.Core.Domain;

/// <summary>
/// The text of a <c>search_text</c> column and of a search term (CRM shared rules §9, TD-07): NFKD, combining marks removed, lower
/// case. "societe" then finds "Société", and Arabic matches with or without diacritics. Both sides must use this class; a
/// change of its rules means writing every stored value again.
/// </summary>
public static class SearchText
{
    /// <summary>
    /// Between two fields. No search term contains it (a line feed is refused in a search), so a term never matches the end of
    /// one field and the start of the next.
    /// </summary>
    public const char FieldSeparator = '\n';

    /// <summary>The value of <c>search_text</c>: the normalised fields that have one, in order.</summary>
    public static string Of(params string?[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return string.Join(FieldSeparator, fields.Where(static field => !string.IsNullOrWhiteSpace(field)).Select(static field => Normalize(field!)));
    }

    /// <summary>Never throws: an unpaired surrogate, which no rules class accepts, becomes U+FFFD.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        // The marks go first: decomposing a long run of them costs the square of its length.
        return RemoveMarks(UnicodeText.Normalize(RemoveMarks(value), NormalizationForm.FormKD)).ToLowerInvariant();
    }

    private static string RemoveMarks(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark))
            {
                text.Append(rune.ToString());
            }
        }

        return text.ToString();
    }
}
