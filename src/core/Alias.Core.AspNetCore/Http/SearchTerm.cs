using Alias.Core.AspNetCore.Security;
using Alias.Core.Domain;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Http;

/// <summary>
/// The <c>search</c> parameter of a list, trimmed: as typed and in NFC. A list with a <c>search_text</c> column compares it with
/// <see cref="Normalized"/>.
/// </summary>
public sealed record SearchTerm(string Typed, string Nfc)
{
    /// <summary>Longest search, in code points of its NFC form.</summary>
    public const int MaxLength = 100;

    private const string Name = "search";

    public bool IsEmpty => Nfc.Length == 0;

    /// <summary>The form of <c>search_text</c>.</summary>
    public string Normalized => SearchText.Normalize(Nfc);

    /// <summary>Metadata of the parameter; <paramref name="description"/> says which fields are searched.</summary>
    public static QueryParameterMetadata Parameter(string description) => new(Name, false, description) { Maximum = MaxLength };

    /// <summary>Adds an error on <c>search</c> for a character that no name can hold, or for a text that is too long.</summary>
    public static SearchTerm Read(IQueryCollection query, ICollection<ProblemFieldError> errors)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(errors);
        var typed = query[Name].ToString().Trim();
        var nfc = UnicodeText.ToNfc(typed, MaxLength);
        if (UnicodeText.HasInvalidLineCharacter(nfc))
        {
            errors.Add(new ProblemFieldError(Name, MessageKeys.ValidationInvalidCharacters));
        }
        else if (UnicodeText.CountCodePoints(nfc) > MaxLength)
        {
            errors.Add(ProblemFieldError.MaxLength(Name, MaxLength));
        }

        return new SearchTerm(typed, nfc);
    }

    /// <summary>Prints no value: people search for names and phone numbers.</summary>
    public override string ToString() => "SearchTerm { [redacted] }";
}
