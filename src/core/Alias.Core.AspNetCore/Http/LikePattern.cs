namespace Alias.Core.AspNetCore.Http;

/// <summary>LIKE and ILIKE patterns that take a user's text literally.</summary>
public static class LikePattern
{
    /// <summary>The escape character to give to <c>EF.Functions.Like</c> and <c>ILike</c>.</summary>
    public const string Escape = "\\";

    /// <summary>The pattern of "contains this text": <c>%</c>, <c>_</c> and <c>\</c> in the text are ordinary characters.</summary>
    public static string Contains(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // The escape character first.
        return "%"
            + text.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal)
            + "%";
    }
}
