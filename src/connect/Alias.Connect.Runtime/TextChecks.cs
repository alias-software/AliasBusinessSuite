namespace Alias.Connect.Runtime;

/// <summary>
/// Character checks shared by the runner (record validation, dead-letter cleaning) and the watermark marker (review
/// round 3, N-1): one definition of "control character" and "well-formed UTF-16".
/// </summary>
internal static class TextChecks
{
    /// <summary>C0 control characters other than tab, CR and LF, and DEL. PostgreSQL rejects NUL in text and jsonb.</summary>
    public static bool HasControlCharacter(string? value) =>
        value is not null && value.Any(IsControlCharacter);

    /// <summary>No lone UTF-16 surrogate (Npgsql cannot encode one).</summary>
    public static bool IsWellFormedUtf16(string? value)
    {
        if (value is null)
        {
            return true;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>No C0 control character at all (tab, CR and LF included), no DEL, well-formed UTF-16.</summary>
    public static bool IsPlainText(string value) =>
        !value.Any(c => c < ' ' || c == '\u007f') && IsWellFormedUtf16(value);

    /// <summary>
    /// Replaces control characters (see <see cref="HasControlCharacter"/>) and lone surrogates (including one left by
    /// truncation) with U+FFFD, for dead-letter storage. Returns the same instance when nothing needs replacing.
    /// </summary>
    public static string Clean(string value) =>
        HasControlCharacter(value) || !IsWellFormedUtf16(value)
            ? string.Create(value.Length, value, (span, source) =>
            {
                for (var i = 0; i < source.Length; i++)
                {
                    var c = source[i];
                    if (char.IsHighSurrogate(c) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
                    {
                        span[i] = c;
                        span[++i] = source[i];
                        continue;
                    }

                    span[i] = IsControlCharacter(c) || char.IsSurrogate(c) ? '\uFFFD' : c;
                }
            })
            : value;

    private static bool IsControlCharacter(char c) => (c < ' ' && c is not '\t' and not '\r' and not '\n') || c == '\u007f';
}
