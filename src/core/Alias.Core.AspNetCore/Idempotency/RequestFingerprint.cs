using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;

namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>
/// SHA-256 of the canonical request (ADR-0008): the JSON array <c>[method, route template, route values, body]</c> with
/// object members sorted ordinally, no whitespace, strings unescaped and re-encoded one way, and numbers kept as written
/// (<c>1.0</c> and <c>1</c> are different requests).
/// </summary>
internal static class RequestFingerprint
{
    /// <summary>Null when a string of the body cannot be decoded (an unpaired surrogate escape): the body is malformed.</summary>
    public static byte[]? Compute(string method, string routeTemplate, RouteValueDictionary routeValues, JsonElement? body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(method);
            writer.WriteStringValue(routeTemplate);
            writer.WriteStartObject();
            foreach (var (name, value) in routeValues.OrderBy(static v => v.Key, StringComparer.Ordinal))
            {
                writer.WriteString(name, Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
            try
            {
                if (body is { } root)
                {
                    WriteCanonical(writer, root);
                }
                else
                {
                    writer.WriteNullValue();
                }
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            writer.WriteEndArray();
        }

        return SHA256.HashData(buffer.WrittenSpan);
    }

    /// <summary>Recursion is bounded by the depth limit of <see cref="JsonDocument"/> (64).</summary>
    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in element.EnumerateObject().OrderBy(static m => m.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteCanonical(writer, member.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            default:
                writer.WriteRawValue(element.GetRawText());
                break;
        }
    }
}
