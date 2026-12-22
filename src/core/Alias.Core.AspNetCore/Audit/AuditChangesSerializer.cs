using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Alias.Core.Audit;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// Serialises the field changes of an audit entry into the <c>changes</c> column (ADR-0006, T04 brief items 3 and 8):
/// <list type="bullet">
/// <item><c>{ "&lt;field&gt;": { "before": v, "after": v } }</c> for <see cref="AuditFieldClassification.Plain"/>;</item>
/// <item><see cref="AuditFieldClassification.Secret"/> → both values <see cref="Redacted"/> (the value never reaches the row);</item>
/// <item>safety net: a field whose name contains one of <see cref="SecretNameFragments"/> (case-insensitive) is redacted
/// like a secret whatever its classification, including <c>Personal</c>;</item>
/// <item><see cref="AuditFieldClassification.Personal"/> → <c>{ "changed": true }</c> without values (interim rule, owner
/// and legal review to confirm: D-12, PP-06, PP-08);</item>
/// <item>when the stored text (PostgreSQL <c>jsonb</c> output, measured by <see cref="StoredSize"/>) would exceed
/// <see cref="MaxBytes"/> UTF-8 bytes, every value is dropped: <c>{ "truncated": true, "fields": [names] }</c>; if even the
/// names do not fit, the trailing names are dropped and <c>"omittedFields"</c> gives their number;</item>
/// <item>no changes → null (SQL NULL).</item>
/// </list>
/// Values are written as JSON primitives: strings, booleans and numbers as such, <see cref="Guid"/> as <c>D</c> text,
/// dates in ISO 8601 (round-trip), enums by name, anything else as its invariant-culture text; an object graph is never
/// walked. U+0000 (refused by <c>jsonb</c>) and unpaired surrogates are replaced by U+FFFD. Field names must be unique and
/// not blank.
/// </summary>
internal static class AuditChangesSerializer
{
    public const string Redacted = "[redacted]";

    /// <summary>Largest stored <c>changes</c> document, in UTF-8 bytes of its <c>jsonb</c> text.</summary>
    public const int MaxBytes = 8 * 1024;

    /// <summary>Field-name fragments that are always redacted (lead decision, T04 item 3).</summary>
    public static IReadOnlyList<string> SecretNameFragments { get; } =
        new[] { "password", "secret", "token", "credential", "apikey", "api_key", "connectionstring" };

    public static string? Serialize(IReadOnlyList<AuditFieldChange>? changes)
    {
        if (changes is null || changes.Count == 0)
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            ArgumentNullException.ThrowIfNull(change, nameof(changes));
            ArgumentException.ThrowIfNullOrWhiteSpace(change.Field, nameof(changes));
            if (!names.Add(change.Field))
            {
                throw new ArgumentException($"Audit field '{change.Field}' appears more than once.", nameof(changes));
            }
        }

        var full = Write(writer =>
        {
            writer.WriteStartObject();
            foreach (var change in changes)
            {
                writer.WritePropertyName(Clean(change.Field));
                WriteChange(writer, change);
            }

            writer.WriteEndObject();
        });
        return StoredSize(full) <= MaxBytes ? full : Truncated(changes);
    }

    /// <summary>A one-property object <c>{ "name": "value" }</c> written by the service itself (e.g. the throttled action).</summary>
    public static string SerializeProperty(string name, string value) => Write(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString(Clean(name), Clean(value));
        writer.WriteEndObject();
    });

    /// <summary>True when the field name matches the secret safety net.</summary>
    public static bool IsSecretName(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return SecretNameFragments.Any(fragment => field.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// UTF-8 size of <paramref name="json"/> as PostgreSQL prints a <c>jsonb</c> value: <c>": "</c> and <c>", "</c>
    /// separators, non-ASCII characters unescaped, <c>"</c>, <c>\</c> and control characters escaped.
    /// </summary>
    public static int StoredSize(string json)
    {
        using var document = JsonDocument.Parse(json);
        return StoredSize(document.RootElement);
    }

    private static int StoredSize(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                {
                    int size = 2, count = 0;
                    foreach (var property in element.EnumerateObject())
                    {
                        size += StringSize(property.Name) + 2 + StoredSize(property.Value);
                        count++;
                    }

                    return size + (count > 1 ? 2 * (count - 1) : 0);
                }

            case JsonValueKind.Array:
                {
                    int size = 2, count = 0;
                    foreach (var item in element.EnumerateArray())
                    {
                        size += StoredSize(item);
                        count++;
                    }

                    return size + (count > 1 ? 2 * (count - 1) : 0);
                }

            case JsonValueKind.String:
                return StringSize(element.GetString()!);
            default:
                return Encoding.UTF8.GetByteCount(element.GetRawText());
        }
    }

    /// <summary>Size of a JSON string literal in PostgreSQL's <c>jsonb</c> output (<c>escape_json</c>).</summary>
    private static int StringSize(string value)
    {
        var size = 2;
        foreach (var rune in value.EnumerateRunes())
        {
            size += rune.Value switch
            {
                '"' or '\\' or '\b' or '\f' or '\n' or '\r' or '\t' => 2,
                < 0x20 => 6,
                _ => rune.Utf8SequenceLength,
            };
        }

        return size;
    }

    private static void WriteChange(Utf8JsonWriter writer, AuditFieldChange change)
    {
        writer.WriteStartObject();
        if (change.Classification == AuditFieldClassification.Secret || IsSecretName(change.Field))
        {
            writer.WriteString("before", Redacted);
            writer.WriteString("after", Redacted);
        }
        else if (change.Classification == AuditFieldClassification.Personal)
        {
            writer.WriteBoolean("changed", true);
        }
        else
        {
            writer.WritePropertyName("before");
            WriteValue(writer, change.Before);
            writer.WritePropertyName("after");
            WriteValue(writer, change.After);
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string text:
                writer.WriteStringValue(Clean(text));
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case Guid id:
                writer.WriteStringValue(id.ToString("D"));
                break;
            case DateTimeOffset instant:
                writer.WriteStringValue(instant.ToString("O", CultureInfo.InvariantCulture));
                break;
            case DateTime dateTime:
                writer.WriteStringValue(dateTime.ToString("O", CultureInfo.InvariantCulture));
                break;
            case DateOnly date:
                writer.WriteStringValue(date.ToString("O", CultureInfo.InvariantCulture));
                break;
            case Enum enumValue:
                writer.WriteStringValue(enumValue.ToString());
                break;
            case decimal number:
                writer.WriteNumberValue(number);
                break;
            case double number when double.IsFinite(number):
                writer.WriteNumberValue(number);
                break;
            case float number when float.IsFinite(number):
                writer.WriteNumberValue(number);
                break;
            case int or long or short or byte or sbyte or ushort:
                writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            case uint or ulong:
                writer.WriteNumberValue(Convert.ToUInt64(value, CultureInfo.InvariantCulture));
                break;
            default:
                writer.WriteStringValue(Clean(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
                break;
        }
    }

    private static string Truncated(IReadOnlyList<AuditFieldChange> changes)
    {
        // {"truncated": true, "fields": [...], "omittedFields": n}: fixed part plus each name and its ", " separator.
        const int FixedPart = 64;
        var budget = MaxBytes - FixedPart;
        var kept = 0;
        foreach (var change in changes)
        {
            var size = StringSize(Clean(change.Field)) + 2;
            if (size > budget)
            {
                break;
            }

            budget -= size;
            kept++;
        }

        return Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteBoolean("truncated", true);
            writer.WriteStartArray("fields");
            for (var i = 0; i < kept; i++)
            {
                writer.WriteStringValue(Clean(changes[i].Field));
            }

            writer.WriteEndArray();
            if (kept < changes.Count)
            {
                writer.WriteNumber("omittedFields", changes.Count - kept);
            }

            writer.WriteEndObject();
        });
    }

    /// <summary>U+0000 (refused by <c>jsonb</c>) and unpaired surrogates (not encodable) become U+FFFD.</summary>
    private static string Clean(string value)
    {
        if (!value.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') && !value.Contains('\0', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            builder.Append(rune.Value == 0 ? Rune.ReplacementChar : rune);
        }

        return builder.ToString();
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
