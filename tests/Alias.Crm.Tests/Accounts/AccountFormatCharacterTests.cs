using Alias.Crm.Accounts;

namespace Alias.Crm.Tests.Accounts;

/// <summary>
/// T05 security review L-1 / code review L-6: invisible format characters (Unicode Cf) and the separators U+2028/U+2029.
/// Identifiers refuse them; names keep the joiners and direction marks that Arabic, Persian and emoji text needs; a phone
/// loses the bidirectional controls that copied numbers carry. Characters are written as escapes only.
/// </summary>
public sealed class AccountFormatCharacterTests
{
    /// <summary>ZWNJ, ZWJ, LRM, RLM, ALM: allowed in names, cities and the search.</summary>
    private static readonly string[] AllowedInNames = { "\u200C", "\u200D", "\u200E", "\u200F", "\u061C" };

    private static readonly string[] BidiControls =
    {
        "\u200E", "\u200F", "\u061C", "\u202A", "\u202B", "\u202C", "\u202D", "\u202E", "\u2066", "\u2067", "\u2068", "\u2069"
    };

    /// <summary>
    /// Refused everywhere: soft hyphen, Arabic number sign, Mongolian vowel separator, ZWSP, word joiner, invisible times,
    /// deprecated U+206A, BOM, interlinear anchor, line and paragraph separators, and supplementary-plane characters
    /// (Kaithi number sign, shorthand overlap, musical beam, language tag, tag letter).
    /// </summary>
    private static readonly string[] AlwaysRefused =
    {
        "\u00AD", "\u0600", "\u180E", "\u200B", "\u2060", "\u2062", "\u206A", "\uFEFF", "\uFFF9", "\u2028", "\u2029",
        "\U000110BD", "\U0001BCA0", "\U0001D173", "\U000E0001", "\U000E0067"
    };

    /// <summary>Embeddings, overrides and isolates: they can reorder the text around a name.</summary>
    private static IEnumerable<string> RefusedInNames => AlwaysRefused.Concat(BidiControls.Except(AllowedInNames));

    private static IEnumerable<string> All => AlwaysRefused.Concat(BidiControls).Concat(AllowedInNames).Distinct();

    public static TheoryData<string, string> Refused()
    {
        var data = new TheoryData<string, string>();
        foreach (var character in All)
        {
            data.Add("code", Label(character));
            data.Add("email", Label(character));
        }

        foreach (var character in RefusedInNames)
        {
            data.Add("name", Label(character));
            data.Add("city", Label(character));
        }

        foreach (var character in All.Except(BidiControls))
        {
            data.Add("phone", Label(character));
        }

        return data;
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-1 a format character or a line separator inside a value is InvalidCharacters")]
    [MemberData(nameof(Refused))]
    public void FormatCharacterIsRefused(string field, string codePoint)
    {
        var violation = Assert.Single(Check(Input(field, codePoint)));

        Assert.Equal(new AccountRuleViolation(field, AccountRule.InvalidCharacters), violation);
    }

    public static TheoryData<string, string> Allowed()
    {
        var data = new TheoryData<string, string>();
        foreach (var character in AllowedInNames)
        {
            data.Add("name", Label(character));
            data.Add("city", Label(character));
        }

        return data;
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-1 a joiner or a direction mark in a name or a city is accepted and kept")]
    [MemberData(nameof(Allowed))]
    public void JoinersAndMarksAreKeptInNames(string field, string codePoint)
    {
        var input = Input(field, codePoint);

        Assert.Empty(Check(input));
        var normalized = AccountRules.Normalize(input);
        Assert.Equal((input.Name, input.City), (normalized.Name, normalized.City));
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 a phone loses every bidirectional control, then the spaces around it")]
    public void PhoneLosesBidiControls()
    {
        foreach (var control in BidiControls)
        {
            var input = new AccountInput("Atlas", Phone: control + " +212 " + control + "522 00 00 00 " + control);

            Assert.Equal("+212 522 00 00 00", AccountRules.Normalize(input).Phone);
            Assert.Empty(Check(input));
        }
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 a phone made only of bidirectional controls and spaces is no phone")]
    public void PhoneOfControlsIsNull()
    {
        Assert.Null(AccountRules.Normalize(new AccountInput("Atlas", Phone: "\u202A \u202C")).Phone);
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-1 a name without a visible character counts as missing")]
    [InlineData("\u200D\u200D")]
    [InlineData("\u200E \u200F")]
    [InlineData("\u061C\u200C\u200C")]
    [InlineData("\u200B\u200B")]
    [InlineData("\u2060\u00A0\u2060")]
    [InlineData("\u3164\u3164")]
    [InlineData("\u115F\u1160\uFFA0")]
    [InlineData("\u2800\u2800")]
    [InlineData("\uFE0F\uFE0F")]
    public void InvisibleNameIsRequired(string name)
    {
        Assert.Equal(new AccountRuleViolation("name", AccountRule.Required), Assert.Single(Check(new AccountInput(name))));
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-1 letters, digits, symbols and emoji are visible in any script")]
    [InlineData("\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645")]
    [InlineData("\u200F\u0634\u0631\u0643\u0629")]
    [InlineData("\u0915\u094D\u200D\u0937")]
    [InlineData("\U0001F468\u200D\U0001F4BB")]
    [InlineData("3M")]
    [InlineData("\u5317\u4EAC")]
    [InlineData("\U00020000\U00020000")]
    public void VisibleNameIsAccepted(string name)
    {
        Assert.Empty(Check(new AccountInput(name)));
    }

    private static IReadOnlyList<AccountRuleViolation> Check(AccountInput input) => AccountRules.Validate(AccountRules.Normalize(input));

    /// <summary>A valid account whose <paramref name="field"/> holds the character between two ordinary ones.</summary>
    private static AccountInput Input(string field, string codePoint)
    {
        var character = char.ConvertFromUtf32(int.Parse(codePoint[2..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture));
        return field switch
        {
            "name" => new AccountInput("Atl" + character + "as"),
            "code" => new AccountInput("Atlas", Code: "CLI" + character + "01"),
            "email" => new AccountInput("Atlas", Email: "ach" + character + "ats@atlas.example"),
            "phone" => new AccountInput("Atlas", Phone: "0522" + character + "00"),
            "city" => new AccountInput("Atlas", City: "Ra" + character + "bat"),
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
    }

    /// <summary>Test data holds the code point as text, so that the names of the cases show it.</summary>
    private static string Label(string character) =>
        "U+" + char.ConvertToUtf32(character, 0).ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
}
