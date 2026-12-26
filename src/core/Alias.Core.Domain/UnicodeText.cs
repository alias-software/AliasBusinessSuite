using System.Text;

namespace Alias.Core.Domain;

/// <summary>Text checks that agree with PostgreSQL (ADR-0008): lengths in code points, no character it cannot store.</summary>
public static class UnicodeText
{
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
}
