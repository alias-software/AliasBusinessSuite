using System.Buffers;
using System.Globalization;
using System.Text;

namespace Alias.Core.Domain;

/// <summary>Text checks that agree with PostgreSQL (ADR-0008): lengths in code points, no character it cannot store.</summary>
public static class UnicodeText
{
    /// <summary>The most code points that the canonical decomposition of one code point has (U+1F82, for example).</summary>
    private const int MaxDecomposition = 4;

    /// <summary>
    /// The number of Unicode scalar values, as PostgreSQL counts <c>char_length</c> and <c>varchar(n)</c> (not UTF-16
    /// units: an emoji is 1). An unpaired surrogate counts as one.
    /// </summary>
    public static int CountCodePoints(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// True when <paramref name="value"/> holds a control character (Unicode Cc: C0 including U+0000, DEL, C1) or an unpaired
    /// surrogate. PostgreSQL rejects U+0000 in text and Npgsql cannot encode an unpaired surrogate; without this check
    /// either would end as a server error.
    /// </summary>
    public static bool HasControlOrInvalidCharacter(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsControl(value[i]))
            {
                return true;
            }

            if (char.IsSurrogate(value[i]))
            {
                if (i + 1 >= value.Length || !char.IsSurrogatePair(value[i], value[i + 1]))
                {
                    return true;
                }

                i++;
            }
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="value"/> holds a format character (Unicode Cf: zero-width space, soft hyphen, bidirectional
    /// controls, language tags…) or a line or paragraph separator (U+2028, U+2029). They are invisible, so two values that
    /// look the same would differ. <paramref name="allowJoinersAndMarks"/> accepts the joiners and direction marks that
    /// Arabic, Persian and emoji text needs (U+200C to U+200F, U+061C).
    /// </summary>
    public static bool HasFormatCharacter(string value, bool allowJoinersAndMarks)
    {
        ArgumentNullException.ThrowIfNull(value);
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                && !(allowJoinersAndMarks && rune.Value is (>= 0x200C and <= 0x200F) or 0x061C))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Unicode NFC, as PostgreSQL <c>normalize()</c>; never throws. A value with an unpaired surrogate has no NFC and comes back
    /// unchanged, for <see cref="HasControlOrInvalidCharacter"/> to refuse. .NET also refuses the noncharacter U+FFFE, which
    /// PostgreSQL accepts and which combines with nothing: the text around it is normalised.
    /// <para>A value that cannot fit in <paramref name="maxCodePoints"/> in NFC also comes back unchanged, still too long for the
    /// caller's length check: the cost of normalising grows with the square of a run of combining marks.</para>
    /// </summary>
    public static string ToNfc(string value, int maxCodePoints)
    {
        ArgumentNullException.ThrowIfNull(value);
        return CountCodePoints(value) > (long)MaxDecomposition * maxCodePoints ? value : Normalize(value, NormalizationForm.FormC);
    }

    /// <summary>
    /// The rules of <see cref="ToNfc"/> for any form, without its bound on the length: the caller limits runs of combining marks.
    /// </summary>
    internal static string Normalize(string value, NormalizationForm form) =>
        HasUnpairedSurrogate(value)
            ? value
            : string.Join('\uFFFE', value.Split('\uFFFE').Select(part => part.Normalize(form)));

    /// <summary>
    /// True when <paramref name="value"/> holds a character that an identifier (code, e-mail, phone) does not accept: control,
    /// format, line and paragraph separator characters (Cc, Cf, U+2028, U+2029) and unpaired surrogates. Other invisible
    /// characters, such as U+3164 or a combining grapheme joiner, are accepted.
    /// </summary>
    public static bool HasInvalidIdentifierCharacter(string value) =>
        HasControlOrInvalidCharacter(value) || HasFormatCharacter(value, allowJoinersAndMarks: false);

    /// <summary>
    /// True when <paramref name="value"/> holds a character that a single line of text (a name, a city, a search) does not
    /// accept: as an identifier, but joiners and direction marks are allowed.
    /// </summary>
    public static bool HasInvalidLineCharacter(string value) =>
        HasControlOrInvalidCharacter(value) || HasFormatCharacter(value, allowJoinersAndMarks: true);

    /// <summary>Removes the bidirectional controls (U+200E, U+200F, U+061C, U+202A to U+202E, U+2066 to U+2069).</summary>
    public static string RemoveBidiControls(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return string.Concat(value.Where(static c => !IsBidiControl(c)));
    }

    /// <summary>
    /// True when at least one character can be seen: not a space, a separator, a control or format character, a combining
    /// mark on its own, or one of the letters and symbols that Unicode defines as blank.
    /// </summary>
    public static bool HasVisibleCharacter(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.EnumerateRunes().Any(static rune => !IsInvisible(rune));
    }

    private static bool HasUnpairedSurrogate(string value)
    {
        for (var rest = value.AsSpan(); !rest.IsEmpty;)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var length) != OperationStatus.Done)
            {
                return true;
            }

            rest = rest[length..];
        }

        return false;
    }

    private static bool IsBidiControl(char c) =>
        c is '\u200E' or '\u200F' or '\u061C' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    private static bool IsInvisible(Rune rune) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark => true,

        // Hangul fillers and the blank Braille pattern.
        _ => rune.Value is 0x115F or 0x1160 or 0x3164 or 0xFFA0 or 0x2800,
    };
}
