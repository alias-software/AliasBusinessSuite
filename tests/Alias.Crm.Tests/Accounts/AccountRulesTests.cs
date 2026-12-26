using System.Globalization;

namespace Alias.Crm.Tests.Accounts;

/// <summary>
/// AT-M1-04 (unit part): the shared account rules (T05 brief item 2; M1 §3, D-10) — normalisation, every rule with its
/// boundaries counted in Unicode code points (U+20000 and emoji cases, T06a R4-L1 / lead decision 5), ASCII-only ICE
/// digits, the full ISO 3166-1 list (EH accepted, XX rejected), control characters, and one violation per field.
/// </summary>
public sealed class AccountRulesTests
{
    private const string Astral = "\U00020000";

    private const string Emoji = "\U0001F600";

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static string Email(int length)
    {
        const string Domain = "@atlas.example";
        return new string('a', length - Domain.Length) + Domain;
    }

    [Fact(DisplayName = "AT-M1-04 Normalize trims every value and maps blank optionals to null")]
    public void NormalizeTrimsAndBlanksBecomeNull()
    {
        var normalized = AccountRulesContract.Normalize(new RulesInput("  Atlas  ", " C-1 ", " 001234567000089 ", "  a@b.ma ", "   ", "\t", " fr "));

        Assert.Equal(new RulesInput("Atlas", "C-1", "001234567000089", "a@b.ma", null, null, "FR"), normalized);
    }

    [Theory(DisplayName = "AT-M1-04 Normalize upper-cases the country with the invariant culture and defaults a missing one to MA")]
    [InlineData("ma", "MA")]
    [InlineData(" eh ", "EH")]
    [InlineData("ci", "CI")]
    [InlineData("it", "IT")]
    [InlineData(null, "MA")]
    [InlineData("", "MA")]
    [InlineData("   ", "MA")]
    public void NormalizeCountry(string? sent, string expected)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // Turkish casing maps "i" to "İ" (U+0130): the rule must not depend on the current culture.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.Equal(expected, AccountRulesContract.Normalize(new RulesInput("Atlas", CountryCode: sent)).CountryCode);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact(DisplayName = "AT-M1-04 Normalize turns a blank name into a value that Validate reports as required")]
    public void BlankNameIsRequired()
    {
        var normalized = AccountRulesContract.Normalize(new RulesInput("   "));

        Assert.True(string.IsNullOrEmpty(normalized.Name));
        Assert.Equal(new[] { new RulesViolation("name", "Required", null) }, AccountRulesContract.Validate(normalized));
    }

    [Fact(DisplayName = "AT-M1-04 valid values give no violation")]
    public void ValidValuesPass()
    {
        var input = new RulesInput("Atlas Négoce", "CLI-0001", "000000000000015", "achats@atlas.example", "+212 522 00 00 00", "Casablanca", "MA");

        Assert.Empty(AccountRulesContract.Validate(input));
    }

    public static TheoryData<string, RulesInput, string, string, int?> Violations()
    {
        var data = new TheoryData<string, RulesInput, string, string, int?>();
        // label, normalised input, field, rule, limit
        data.Add("name null", new RulesInput(null, CountryCode: "MA"), "name", "Required", null);
        data.Add("name empty", new RulesInput(string.Empty, CountryCode: "MA"), "name", "Required", null);
        data.Add("name 1", new RulesInput("A", CountryCode: "MA"), "name", "MinLength", 2);
        data.Add("name one emoji", new RulesInput(Emoji, CountryCode: "MA"), "name", "MinLength", 2);
        data.Add("name one U+20000", new RulesInput(Astral, CountryCode: "MA"), "name", "MinLength", 2);
        data.Add("name 201", new RulesInput(new string('n', 201), CountryCode: "MA"), "name", "MaxLength", 200);
        data.Add("name 201 U+20000", new RulesInput(Repeat(Astral, 201), CountryCode: "MA"), "name", "MaxLength", 200);
        data.Add("code 31", new RulesInput("Atlas", Code: new string('c', 31), CountryCode: "MA"), "code", "MaxLength", 30);
        data.Add("code 31 U+20000", new RulesInput("Atlas", Code: Repeat(Astral, 31), CountryCode: "MA"), "code", "MaxLength", 30);
        data.Add("phone 31", new RulesInput("Atlas", Phone: new string('1', 31), CountryCode: "MA"), "phone", "MaxLength", 30);
        data.Add("phone 31 U+20000", new RulesInput("Atlas", Phone: Repeat(Astral, 31), CountryCode: "MA"), "phone", "MaxLength", 30);
        data.Add("city 101", new RulesInput("Atlas", City: new string('v', 101), CountryCode: "MA"), "city", "MaxLength", 100);
        data.Add("email 255", new RulesInput("Atlas", Email: Email(255), CountryCode: "MA"), "email", "MaxLength", 254);
        data.Add("email no at", new RulesInput("Atlas", Email: "atlas.example", CountryCode: "MA"), "email", "Email", null);
        data.Add("email no dot", new RulesInput("Atlas", Email: "achats@atlas", CountryCode: "MA"), "email", "Email", null);
        data.Add("email two ats", new RulesInput("Atlas", Email: "a@b@atlas.example", CountryCode: "MA"), "email", "Email", null);
        data.Add("email space", new RulesInput("Atlas", Email: "a b@atlas.example", CountryCode: "MA"), "email", "Email", null);
        data.Add("ice 14", new RulesInput("Atlas", Ice: "00123456700008", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice 16", new RulesInput("Atlas", Ice: "0012345670000890", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice letter", new RulesInput("Atlas", Ice: "00123456700008X", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice arabic-indic", new RulesInput("Atlas", Ice: "\u0660\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0660\u0660\u0660\u0660\u0668\u0669", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice extended arabic-indic", new RulesInput("Atlas", Ice: "\u06F0\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F0\u06F0\u06F0\u06F0\u06F8\u06F9", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice full-width", new RulesInput("Atlas", Ice: "\uFF10\uFF10\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17\uFF10\uFF10\uFF10\uFF10\uFF18\uFF19", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("ice devanagari", new RulesInput("Atlas", Ice: "\u0966\u0966\u0967\u0968\u0969\u096A\u096B\u096C\u096D\u0966\u0966\u0966\u0966\u096E\u096F", CountryCode: "MA"), "ice", "Ice", null);
        data.Add("country XX", new RulesInput("Atlas", CountryCode: "XX"), "countryCode", "CountryCode", null);
        data.Add("country ZZ", new RulesInput("Atlas", CountryCode: "ZZ"), "countryCode", "CountryCode", null);
        data.Add("country UK", new RulesInput("Atlas", CountryCode: "UK"), "countryCode", "CountryCode", null);
        data.Add("country XK (user-assigned)", new RulesInput("Atlas", CountryCode: "XK"), "countryCode", "CountryCode", null);
        data.Add("country lower-case (not normalised)", new RulesInput("Atlas", CountryCode: "ma"), "countryCode", "CountryCode", null);
        data.Add("country one letter", new RulesInput("Atlas", CountryCode: "M"), "countryCode", "CountryCode", null);
        data.Add("country three letters", new RulesInput("Atlas", CountryCode: "MAR"), "countryCode", "CountryCode", null);
        data.Add("country null (not normalised)", new RulesInput("Atlas", CountryCode: null), "countryCode", "CountryCode", null);
        data.Add("name U+0000", new RulesInput("Atlas\u0000Négoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name BEL", new RulesInput("Atlas\u0007Négoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name inner tab", new RulesInput("Atlas\tNégoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name inner line feed", new RulesInput("Atlas\nNégoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name DEL", new RulesInput("Atlas\u007FNégoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name C1 U+0085", new RulesInput("Atlas\u0085Négoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("name C1 U+009F", new RulesInput("Atlas\u009FNégoce", CountryCode: "MA"), "name", "InvalidCharacters", null);
        data.Add("code U+0000", new RulesInput("Atlas", Code: "C\u00001", CountryCode: "MA"), "code", "InvalidCharacters", null);
        data.Add("ice U+0000", new RulesInput("Atlas", Ice: "00123456700008\u0000", CountryCode: "MA"), "ice", "InvalidCharacters", null);
        data.Add("email U+0000", new RulesInput("Atlas", Email: "a\u0000b@atlas.example", CountryCode: "MA"), "email", "InvalidCharacters", null);
        data.Add("phone U+0000", new RulesInput("Atlas", Phone: "0522\u0000", CountryCode: "MA"), "phone", "InvalidCharacters", null);
        data.Add("city U+001F", new RulesInput("Atlas", City: "Ra\u001Fbat", CountryCode: "MA"), "city", "InvalidCharacters", null);
        return data;
    }

    [Theory(DisplayName = "AT-M1-04 Validate reports the broken rule, its field and its limit")]
    [MemberData(nameof(Violations))]
    public void ValidateReportsTheRule(string label, RulesInput input, string field, string rule, int? limit)
    {
        var violations = AccountRulesContract.Validate(input);

        Assert.True(
            violations.Count == 1 && violations[0] == new RulesViolation(field, rule, limit),
            $"{label}: expected {field}/{rule}/{limit}, got [{string.Join(", ", violations)}]");
    }

    public static TheoryData<string, RulesInput> Accepted()
    {
        var data = new TheoryData<string, RulesInput>();
        data.Add("name 2", new RulesInput("AB", CountryCode: "MA"));
        data.Add("name two emoji", new RulesInput(Emoji + Emoji, CountryCode: "MA"));
        data.Add("name two U+20000", new RulesInput(Astral + Astral, CountryCode: "MA"));
        data.Add("name 200", new RulesInput(new string('n', 200), CountryCode: "MA"));
        data.Add("name 200 U+20000", new RulesInput(Repeat(Astral, 200), CountryCode: "MA"));
        data.Add("name Arabic", new RulesInput("شركة الأطلس للتجارة", CountryCode: "MA"));
        data.Add("name with ZWJ emoji sequence", new RulesInput("Atlas \U0001F468\u200D\U0001F4BB", CountryCode: "MA"));
        data.Add("code 30", new RulesInput("Atlas", Code: new string('c', 30), CountryCode: "MA"));
        data.Add("code 30 U+20000", new RulesInput("Atlas", Code: Repeat(Astral, 30), CountryCode: "MA"));
        data.Add("phone 30", new RulesInput("Atlas", Phone: new string('1', 30), CountryCode: "MA"));
        data.Add("phone 30 U+20000", new RulesInput("Atlas", Phone: Repeat(Astral, 30), CountryCode: "MA"));
        data.Add("city 100", new RulesInput("Atlas", City: new string('v', 100), CountryCode: "MA"));
        data.Add("city 100 U+20000", new RulesInput("Atlas", City: Repeat(Astral, 100), CountryCode: "MA"));
        data.Add("email 254", new RulesInput("Atlas", Email: Email(254), CountryCode: "MA"));
        data.Add("ice leading zeros", new RulesInput("Atlas", Ice: "000000000000015", CountryCode: "MA"));
        data.Add("country EH", new RulesInput("Atlas", CountryCode: "EH"));
        data.Add("country AX", new RulesInput("Atlas", CountryCode: "AX"));
        data.Add("country ZW", new RulesInput("Atlas", CountryCode: "ZW"));
        data.Add("country SS", new RulesInput("Atlas", CountryCode: "SS"));
        return data;
    }

    [Theory(DisplayName = "AT-M1-04 Validate accepts values at their limits (code points) and every assigned country tested")]
    [MemberData(nameof(Accepted))]
    public void ValidateAcceptsBoundaries(string label, RulesInput input)
    {
        var violations = AccountRulesContract.Validate(input);

        Assert.True(violations.Count == 0, $"{label}: unexpected [{string.Join(", ", violations)}]");
    }

    [Fact(DisplayName = "AT-M1-04 an ICE with a trailing line feed is rejected even without normalisation (no $ before a final newline)")]
    public void IceWithTrailingNewlineIsRejected()
    {
        var violations = AccountRulesContract.Validate(new RulesInput("Atlas", Ice: "001234567000089\n", CountryCode: "MA"));

        Assert.Contains(violations, v => v.Field == "ice");
    }

    [Fact(DisplayName = "AT-M1-04 Validate reports one violation per invalid field, in field order")]
    public void OneViolationPerField()
    {
        var input = new RulesInput("A", new string('c', 31), "123", "pas-une-adresse", new string('1', 31), new string('v', 101), "XX");

        var violations = AccountRulesContract.Validate(input);

        Assert.Equal(
            new[]
            {
                new RulesViolation("name", "MinLength", 2),
                new RulesViolation("code", "MaxLength", 30),
                new RulesViolation("ice", "Ice", null),
                new RulesViolation("email", "Email", null),
                new RulesViolation("phone", "MaxLength", 30),
                new RulesViolation("city", "MaxLength", 100),
                new RulesViolation("countryCode", "CountryCode", null)
            },
            violations);
    }

    [Fact(DisplayName = "AT-M1-04 Normalize then Validate accepts lower-case ma and rejects lower-case xx")]
    public void NormalizeThenValidateCountry()
    {
        Assert.Empty(AccountRulesContract.Validate(AccountRulesContract.Normalize(new RulesInput("Atlas", CountryCode: "ma"))));
        Assert.Equal(
            new[] { new RulesViolation("countryCode", "CountryCode", null) },
            AccountRulesContract.Validate(AccountRulesContract.Normalize(new RulesInput("Atlas", CountryCode: "xx"))));
    }
}
