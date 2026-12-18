using System.Globalization;
using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Runtime;

/// <summary>
/// Text form of a watermark in <c>connect.sync_watermarks.change_marker</c>: the UTC change timestamp (round-trip
/// format) and, when it fits the column and is plain text (no control character, no lone surrogate: review T06a-1),
/// <c>|external id</c> of the last record processed, for diagnosis only. Only the timestamp is read
/// back: the next run reads changes <b>at or after</b> it (overlap, ADR-0007), so records sharing that timestamp are
/// read again and applied idempotently rather than lost.
/// </summary>
internal static class ChangeMarker
{
    public const int MaxLength = 200;

    public static string Format(ErpChangeCursor cursor)
    {
        var timestamp = cursor.ChangedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var id = cursor.ExternalId;
        if (id is null || !IsPlainText(id))
        {
            // A poison id must never make the watermark save fail: that would roll back the page on every run.
            return timestamp;
        }

        var full = timestamp + "|" + id;
        return full.Length <= MaxLength ? full : timestamp;
    }

    /// <summary>No C0 control character, no DEL, no ill-formed UTF-16.</summary>
    internal static bool IsPlainText(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c < ' ' || c == '\u007f')
            {
                return false;
            }

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <exception cref="FormatException">The marker was not written by <see cref="Format"/>.</exception>
    public static DateTimeOffset ParseTimestamp(string marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        var separator = marker.IndexOf('|', StringComparison.Ordinal);
        var timestamp = separator < 0 ? marker : marker[..separator];
        return DateTimeOffset.TryParseExact(timestamp, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value.ToUniversalTime()
            : throw new FormatException("Unreadable sync watermark.");
    }
}
