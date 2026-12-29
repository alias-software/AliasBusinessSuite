using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Alias.Core.Domain;

/// <summary>
/// An amount and its ISO 4217 currency (ADR-0008, TD-06): <c>{ "amount": "1250.5", "currency": "MAD" }</c> in JSON, two columns
/// <c>numeric(19,4)</c> and <c>char(3)</c> in the database. The amount is a decimal string on the wire, never a JSON number, so
/// that no client reads it as a binary float. Which currencies and how many decimals a company accepts are rules of the module.
/// </summary>
[JsonConverter(typeof(MoneyJsonConverter))]
public sealed partial record Money
{
    /// <summary>Total digits of the column.</summary>
    public const int Precision = 19;

    /// <summary>Decimals of the column.</summary>
    public const int Scale = 4;

    /// <summary>What <see cref="AmountText"/> looks like and <see cref="TryParse"/> accepts: at most 15 digits and 4 decimals.</summary>
    public const string AmountPattern = "^-?[0-9]{1,15}(\\.[0-9]{1,4})?$";

    /// <summary>First amount that does not fit in the column.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    /// <exception cref="ArgumentOutOfRangeException">The amount does not fit in the column without rounding.</exception>
    /// <exception cref="ArgumentException">The currency is not three upper-case letters.</exception>
    public Money(decimal amount, string currency)
    {
        if (!Fits(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "The amount does not fit in numeric(19,4).");
        }

        if (!IsCurrencyCode(currency))
        {
            throw new ArgumentException("A currency is three upper-case letters (ISO 4217).", nameof(currency));
        }

        // Not a negative zero, which would be written "-0".
        Amount = amount == 0 ? 0 : amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    /// <summary>The amount on the wire, in its shortest form: "12.5" whether it was entered as 12.5 or read back as 12.5000.</summary>
    public string AmountText => Amount.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses the two members of a request. A request type declares them as strings and calls this, so that a wrong amount is an
    /// error on its field and not a malformed body.
    /// </summary>
    public static bool TryParse(string? amount, string? currency, [NotNullWhen(true)] out Money? money)
    {
        money = amount is not null && AmountRegex().IsMatch(amount) && IsCurrencyCode(currency)
            ? new Money(decimal.Parse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), currency!)
            : null;
        return money is not null;
    }

    /// <summary>Three upper-case ASCII letters. The list of accepted currencies is a rule of the module.</summary>
    public static bool IsCurrencyCode(string? value) => value is { Length: 3 } && value.All(char.IsAsciiLetterUpper);

    public override string ToString() => AmountText + " " + Currency;

    private static bool Fits(decimal amount) => Math.Abs(amount) < Limit && decimal.Round(amount, Scale) == amount;

    // \z and not $: "$" also accepts a final line feed.
    [GeneratedRegex(@"\A-?[0-9]{1,15}(\.[0-9]{1,4})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AmountRegex();
}

/// <summary>Writes <see cref="Money"/> as in ADR-0008; reading anything else is a <see cref="JsonException"/>.</summary>
public sealed class MoneyJsonConverter : JsonConverter<Money>
{
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var wire = JsonSerializer.Deserialize<Wire>(ref reader, options);
        return Money.TryParse(wire?.Amount, wire?.Currency, out var money)
            ? money
            : throw new JsonException("Not an amount with its currency.");
    }

    public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartObject();
        writer.WriteString("amount", value.AmountText);
        writer.WriteString("currency", value.Currency);
        writer.WriteEndObject();
    }

    private sealed record Wire(
        [property: JsonPropertyName("amount")] string? Amount,
        [property: JsonPropertyName("currency")] string? Currency);
}
