using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Core.Domain;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// Serialises the field changes of an audit entry into the <c>changes</c> column (ADR-0006, T04 brief items 3 and 8):
/// <list type="bullet">
/// <item><c>{ "&lt;field&gt;": { "before": v, "after": v } }</c> for <see cref="AuditFieldClassification.Plain"/>;</item>
/// <item><see cref="AuditFieldClassification.Secret"/> → both values <see cref="Redacted"/> (the value never reaches the row);</item>
/// <item>secret safety net (<see cref="IsSecretName"/>): a field whose normalised name contains one of
/// <see cref="SecretNameFragments"/>, or has one of <see cref="SecretNameWords"/> as a whole token, is redacted like a
/// secret whatever its classification, including <c>Personal</c>;</item>
/// <item><see cref="AuditFieldClassification.Personal"/> → <c>{ "changed": true }</c> without values (interim rule, owner
/// and legal review to confirm: D-12, PP-06, PP-08); personal safety net (<see cref="IsPersonalName"/>): a field marked
/// <c>Plain</c> whose normalised name contains one of <see cref="PersonalNameFragments"/>, or has one of
/// <see cref="PersonalNameWords"/> as a whole token, is stored the same way (the secret safety net still wins);</item>
/// <item>token-based matching (security review round 3 P-05): the name is cut into tokens by <see cref="NameWords"/>.
/// Distinctive terms (fragments) match anywhere in the tokens joined (<c>mot_de_passe</c> is <c>motdepasse</c>); short
/// terms (words: <c>pin</c>, <c>otp</c>, <c>mdp</c>, <c>tel</c>, <c>gsm</c>, <c>fax</c>, <c>cin</c>, …) match only a whole
/// token, never a substring nor a prefix, so <c>hotel</c>, <c>telemetry</c>, <c>vaccine</c>, <c>pinned</c> or
/// <c>cmdParser</c> do not match. Known limit: a short term glued to another word without a separator or a case change
/// (<c>numtel</c>, <c>nouveaumdp</c>) is not matched; the classification at the call site remains the primary rule.</item>
/// <item>when the stored text (PostgreSQL <c>jsonb</c> output, measured by <see cref="StoredSize"/>, numbers in the fixed
/// notation of <c>numeric</c>) would exceed <see cref="MaxBytes"/> UTF-8 bytes, every value is dropped:
/// <c>{ "truncated": true, "fields": [names] }</c>; if even the names do not fit, the trailing names are dropped and
/// <c>"omittedFields"</c> gives their number;</item>
/// <item>no changes → null (SQL NULL).</item>
/// </list>
/// Values must be scalars (fail closed: any other type → <see cref="ArgumentException"/>, whatever the classification, so
/// an object graph is never walked nor printed): <see cref="string"/>, <see cref="bool"/>, the integer types,
/// <see cref="decimal"/>, <see cref="double"/> and <see cref="float"/> (a non-finite one as its text), <see cref="Guid"/>
/// (<c>D</c> text), <see cref="DateTimeOffset"/>, <see cref="DateTime"/>, <see cref="DateOnly"/> and <see cref="TimeOnly"/>
/// (ISO 8601 round-trip text) and enums (by name). U+0000 (refused by <c>jsonb</c>) and unpaired surrogates are replaced by
/// U+FFFD. Field names must be unique and not blank. Names are normalised for both safety nets by <see cref="NameWords"/>.
/// </summary>
internal static class AuditChangesSerializer
{
    public const string Redacted = "[redacted]";

    /// <summary>Largest stored <c>changes</c> document, in UTF-8 bytes of its <c>jsonb</c> text.</summary>
    public const int MaxBytes = 8 * 1024;

    /// <summary>
    /// Fragments of a normalised field name (<see cref="NameWords"/> joined) that are always redacted (lead decision, T04
    /// item 3; security review round 2 F-04). <c>api_key</c>, <c>private-key</c> or <c>Connection.String</c> normalise to
    /// the fragments below.
    /// </summary>
    public static IReadOnlyList<string> SecretNameFragments { get; } = new[]
    {
        "password", "passwd", "pwd", "passphrase", "secret", "token", "credential", "apikey", "privatekey",
        "connectionstring", "connstr", "securitystamp", "cookie", "authorization", "session", "pincode",
        "motdepasse", "jeton",
    };

    /// <summary>
    /// Short secret names that match only as a whole token of the field name (<c>pin</c>, <c>card_pin</c>, <c>otpCode</c>,
    /// <c>nouveau_mdp</c>), so that <c>shipping</c>, <c>footprint</c>, <c>pinned</c> or <c>cmdParser</c> are not redacted.
    /// </summary>
    public static IReadOnlyList<string> SecretNameWords { get; } = new[] { "pin", "otp", "totp", "hotp", "mdp" };

    /// <summary>
    /// Fragments of a normalised field name that mark personal data (security review round 2 F-06, round 3 P-05). <c>mail</c>
    /// also matches inside a token (<c>adressemail</c>, <c>mailbox</c>): a false positive only hides a value.
    /// </summary>
    public static IReadOnlyList<string> PersonalNameFragments { get; } = new[] { "email", "phone", "mobile", "courriel", "mail" };

    /// <summary>
    /// Short personal names that match only as a whole token (<c>tel</c>, <c>N° Tél</c>, <c>numero_cin</c>; not <c>hotel</c>,
    /// <c>telemetry</c>, <c>vaccine</c>, <c>cinema</c>).
    /// </summary>
    public static IReadOnlyList<string> PersonalNameWords { get; } = new[] { "tel", "gsm", "fax", "cin" };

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

            if (!IsScalar(change.Before) || !IsScalar(change.After))
            {
                throw new ArgumentException(
                    $"Audit field '{change.Field}' has a value that is not a supported scalar type.",
                    nameof(changes));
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

    /// <summary>
    /// <c>changes</c> of a <c>core.audit.denials_throttled</c> row: <c>{ "action": "…" }</c>, plus <c>"suppressed": n</c> when
    /// the number of denials of the key suppressed since its previous throttled row is known (n &gt; 0).
    /// </summary>
    public static string SerializeThrottled(string action, int suppressed) => Write(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("action", Clean(action));
        if (suppressed > 0)
        {
            writer.WriteNumber("suppressed", suppressed);
        }

        writer.WriteEndObject();
    });

    /// <summary>True when the field name matches the secret safety net (normalised, see <see cref="NameWords"/>).</summary>
    public static bool IsSecretName(string field) => Matches(field, SecretNameFragments, SecretNameWords);

    /// <summary>True when the field name matches the personal-data safety net (normalised, see <see cref="NameWords"/>).</summary>
    public static bool IsPersonalName(string field) => Matches(field, PersonalNameFragments, PersonalNameWords);

    /// <summary>
    /// The tokens of a field name (P-05): NFKD normalisation (compatibility forms such as full-width letters or <c>º</c>
    /// become plain letters; accents are split off), combining marks (Mn) and format characters (Cf, e.g. U+200B, U+00AD)
    /// dropped so they join their neighbours (<c>tél</c> is <c>tel</c>, <c>pa\u0301ssword</c> is <c>password</c>), lowercase,
    /// only letters and digits kept. Tokens are split at every other character (separators, punctuation, <c>°</c>), at
    /// lower-to-upper case changes (<c>sessionId</c>), before the last capital of a capital run followed by a lowercase letter
    /// (<c>CINNumber</c> is <c>cin</c>, <c>number</c>) and between letters and digits. The safety nets match fragments on the
    /// tokens joined, and short names on whole tokens.
    /// </summary>
    public static IReadOnlyList<string> NameWords(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var normalized = Clean(field).Normalize(NormalizationForm.FormKD);
        var words = new List<string>();
        var word = new StringBuilder();
        var previous = UnicodeCategory.OtherNotAssigned;
        for (var i = 0; i < normalized.Length; i++)
        {
            var character = normalized[i];
            var category = char.GetUnicodeCategory(character);
            if (!char.IsLetterOrDigit(character))
            {
                if (category is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark)
                {
                    continue; // invisible: joins its neighbours ("pass\u200Bword" is "password", "te\u0301l" is "tel").
                }

                Flush(words, word);
                previous = UnicodeCategory.OtherNotAssigned;
                continue;
            }

            var acronymEnd = previous == UnicodeCategory.UppercaseLetter
                && category == UnicodeCategory.UppercaseLetter
                && i + 1 < normalized.Length
                && char.IsLower(normalized[i + 1]);
            var boundary = word.Length > 0
                && ((previous == UnicodeCategory.LowercaseLetter && category == UnicodeCategory.UppercaseLetter)
                    || acronymEnd
                    || (IsDigitCategory(category) != IsDigitCategory(previous)));
            if (boundary)
            {
                Flush(words, word);
            }

            word.Append(char.ToLowerInvariant(character));
            previous = category;
        }

        Flush(words, word);
        return words;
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
            case JsonValueKind.Number:
                return NumericSize(element.GetRawText());
            default:
                return Encoding.UTF8.GetByteCount(element.GetRawText());
        }
    }

    /// <summary>
    /// Length of a JSON number as PostgreSQL prints the <c>numeric</c> inside <c>jsonb</c>: fixed notation, no exponent,
    /// display scale = fraction digits minus exponent (so <c>1E+300</c> prints 301 digits and <c>1E-300</c> 302
    /// characters). An upper bound for a negative zero (printed without its sign).
    /// </summary>
    private static int NumericSize(string number)
    {
        var text = number.AsSpan();
        var size = 0;
        if (text.Length > 0 && text[0] == '-')
        {
            size = 1;
            text = text[1..];
        }

        var exponent = 0;
        var e = text.IndexOfAny('e', 'E');
        if (e >= 0)
        {
            exponent = int.Parse(text[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            text = text[..e];
        }

        var point = text.IndexOf('.');
        var integer = point >= 0 ? text[..point] : text;
        var fraction = point >= 0 ? text[(point + 1)..] : ReadOnlySpan<char>.Empty;

        // Integer part once the exponent moves the decimal point: the digits before it (zero-padded), leading zeros
        // removed, at least "0".
        var mantissa = string.Concat(integer, fraction);
        var pointAt = integer.Length + exponent;
        var head = mantissa.AsSpan(0, Math.Clamp(pointAt, 0, mantissa.Length));
        var leadingZeros = head.Length - head.TrimStart('0').Length;
        var integerDigits = pointAt <= 0 || leadingZeros == head.Length ? 1 : pointAt - leadingZeros;
        var scale = Math.Max(0, fraction.Length - exponent);
        return size + integerDigits + (scale > 0 ? 1 + scale : 0);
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
        else if (change.Classification == AuditFieldClassification.Personal || IsPersonalName(change.Field))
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
            case TimeOnly time:
                writer.WriteStringValue(time.ToString("O", CultureInfo.InvariantCulture));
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
            case double or float:
                // Not finite: NaN and infinities are not JSON numbers.
                writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
            default:
                // Unreachable: Serialize refuses non-scalar values first (IsScalar).
                throw new ArgumentException("Unsupported audit value type.", nameof(value));
        }
    }

    /// <summary>The value types written by <see cref="WriteValue"/> (L-1: anything else is refused).</summary>
    private static bool IsScalar(object? value) => value is null
        or string or bool or Guid or DateTimeOffset or DateTime or DateOnly or TimeOnly or Enum
        or decimal or double or float or int or long or short or byte or sbyte or ushort or uint or ulong;

    private static bool Matches(string field, IReadOnlyList<string> fragments, IReadOnlyList<string> wholeWords)
    {
        var words = NameWords(field);
        var joined = string.Concat(words);
        return fragments.Any(fragment => joined.Contains(fragment, StringComparison.Ordinal))
            || words.Any(word => wholeWords.Contains(word, StringComparer.Ordinal));
    }

    private static bool IsDigitCategory(UnicodeCategory category) =>
        category is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

    private static void Flush(List<string> words, StringBuilder word)
    {
        if (word.Length > 0)
        {
            words.Add(word.ToString());
            word.Clear();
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
