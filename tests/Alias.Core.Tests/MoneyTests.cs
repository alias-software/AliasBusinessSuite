using System.Globalization;
using System.Text.Json;
using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>Amounts and currencies (ADR-0008, TD-06).</summary>
public sealed class MoneyTests
{
    [Theory(DisplayName = "M2 F1 an amount is written as text in its shortest form")]
    [InlineData("1250.5000", "1250.5")]
    [InlineData("0.0001", "0.0001")]
    [InlineData("-0.00", "0")]
    [InlineData("-12.30", "-12.3")]
    [InlineData("999999999999999.9999", "999999999999999.9999")]
    public void WritesShortestForm(string typed, string expected)
    {
        Assert.True(Money.TryParse(typed, "MAD", out var money));

        Assert.Equal(expected, money.AmountText);
        Assert.Equal($$"""{"amount":"{{expected}}","currency":"MAD"}""", JsonSerializer.Serialize(money));
        Assert.Equal(money, JsonSerializer.Deserialize<Money>(JsonSerializer.Serialize(money)));
    }

    [Theory(DisplayName = "M2 F1 an amount that is not a plain decimal of 15 digits and 4 decimals is refused, never rounded")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1,5")]
    [InlineData("1.")]
    [InlineData(".5")]
    [InlineData("+1")]
    [InlineData("1e3")]
    [InlineData(" 1")]
    [InlineData("1\n")]
    [InlineData("1.00001")]
    [InlineData("1000000000000000")]
    [InlineData("\u0661\u0662")]
    public void RefusesAmount(string? typed)
    {
        Assert.False(Money.TryParse(typed, "MAD", out var money));
        Assert.Null(money);
    }

    [Theory(DisplayName = "M2 F1 a currency is three upper-case ASCII letters")]
    [InlineData(null)]
    [InlineData("mad")]
    [InlineData("MA")]
    [InlineData("MADX")]
    [InlineData("M\u00C0D")]
    public void RefusesCurrency(string? currency)
    {
        Assert.False(Money.TryParse("1", currency, out _));
        Assert.Throws<ArgumentException>(() => new Money(1, currency!));
    }

    [Fact(DisplayName = "M2 F1 money cannot be built with an amount that the column would round or refuse")]
    public void ConstructorRefusesWhatDoesNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(0.00001m, "MAD"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(-1_000_000_000_000_000m, "MAD"));
    }

    [Theory(DisplayName = "M2 F1 a JSON number, a missing member or another shape is not money")]
    [InlineData("""{"amount":1.5,"currency":"MAD"}""")]
    [InlineData("""{"amount":"1.5"}""")]
    [InlineData("\"1.5 MAD\"")]
    public void RefusesOtherJson(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));
    }

    [Fact(DisplayName = "M2 F1 money does not depend on the culture of the thread")]
    public void IgnoresCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            Assert.True(Money.TryParse("1.5", "MAD", out var money));
            Assert.Equal("1.5 MAD", money.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
