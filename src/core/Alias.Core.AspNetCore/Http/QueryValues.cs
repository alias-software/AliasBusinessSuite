using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Http;

/// <summary>
/// Reads query values for endpoints that answer their own validation problems: framework binding would answer a non-numeric
/// value with a problem that names no field.
/// </summary>
public static class QueryValues
{
    /// <summary>
    /// The integer <paramref name="name"/>, or <paramref name="fallback"/> when absent. False for a repeated, non-numeric or
    /// out-of-range value.
    /// </summary>
    public static bool TryReadInt(IQueryCollection query, string name, int fallback, out int value)
    {
        ArgumentNullException.ThrowIfNull(query);
        var values = query[name];
        if (values.Count == 0)
        {
            value = fallback;
            return true;
        }

        value = 0;
        return values.Count == 1 && int.TryParse(values[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
