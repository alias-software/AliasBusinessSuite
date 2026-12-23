using System.Globalization;
using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Runtime;

/// <summary>
/// Text form of a watermark in <c>connect.sync_watermarks.change_marker</c>: the UTC change timestamp (round-trip
/// format) and, only when the caller allows it, <c>|external id</c> of the last record processed, for diagnosis only.
/// Only the timestamp is read back: the next run reads changes <b>at or after</b> it (overlap, ADR-0007), so records
/// sharing that timestamp are read again and applied idempotently rather than lost; within a run the cursor is kept in
/// memory. The id is therefore never needed for resume. It is written only for a record that was applied to CRM, that
/// the credential redactor does not flag (review round 3, S-1), that is plain text (review T06a-1) and that fits.
/// </summary>
internal static class ChangeMarker
{
    public const int MaxLength = 200;

    /// <param name="cursor">The last record that moves the watermark.</param>
    /// <param name="includeId">
    /// False when the record was rejected (dead letter) or its id carries the credential: such an id must never be stored.
    /// </param>
    public static string Format(ErpChangeCursor cursor, bool includeId)
    {
        var timestamp = cursor.ChangedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var id = cursor.ExternalId;
        if (!includeId || string.IsNullOrEmpty(id) || !TextChecks.IsPlainText(id))
        {
            // A poison id must never make the watermark save fail: that would roll back the page on every run.
            return timestamp;
        }

        var full = timestamp + "|" + id;
        return full.Length <= MaxLength ? full : timestamp;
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
