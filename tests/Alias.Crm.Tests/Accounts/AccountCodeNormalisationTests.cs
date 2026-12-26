using System.Globalization;

namespace Alias.Crm.Tests.Accounts;

/// <summary>
/// D-40, unit part: the shared rules put a code in Unicode NFC and never change its case. Uniqueness is tested against the
/// database (<c>AccountCodeCaseTests</c>).
/// </summary>
public sealed class AccountCodeNormalisationTests
{
    [Theory(DisplayName = "AT-M1-04 D-40 Normalize trims a code and puts it in NFC without changing its case, whatever the culture")]
    [InlineData(" E\u03011 ", "\u00C91")]
    [InlineData("e\u0301-Cli", "\u00E9-Cli")]
    [InlineData("\u212A1", "K1")]
    [InlineData("\u0958", "\u0915\u093C")]
    [InlineData("iI\u0130\u0131-aB", "iI\u0130\u0131-aB")]
    [InlineData("\uFF21\u00DF\uFB01", "\uFF21\u00DF\uFB01")]
    public void CodeIsPutInNfc(string sent, string expected)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.Equal(expected, AccountRulesContract.Normalize(new RulesInput("Atlas", Code: sent)).Code);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory(DisplayName = "AT-M1-04 D-40 a code with an unpaired surrogate is a violation, not an exception of the normalisation")]
    [InlineData("high", 0xD800)]
    [InlineData("low", 0xDC00)]
    public void UnpairedSurrogateIsAViolation(string label, int unit)
    {
        Assert.NotNull(label);
        var normalized = AccountRulesContract.Normalize(new RulesInput("Atlas", Code: "CLI" + (char)unit + "1", CountryCode: "MA"));

        Assert.Equal(new[] { new RulesViolation("code", "InvalidCharacters", null) }, AccountRulesContract.Validate(normalized));
    }
}
