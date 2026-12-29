using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>The normalised search text (CRM shared rules §9, TD-07).</summary>
public sealed class SearchTextTests
{
    [Theory(DisplayName = "M2 F1 search text ignores case, accents, Arabic diacritics and compatibility forms")]
    [InlineData("Soci\u00E9t\u00E9 G\u00E9n\u00E9rale", "societe generale")]
    [InlineData("Socie\u0301te\u0301", "societe")]
    [InlineData("\u0645\u064F\u062D\u064E\u0645\u0651\u064E\u062F", "\u0645\u062D\u0645\u062F")]
    [InlineData("\u0623\u062D\u0645\u062F", "\u0627\u062D\u0645\u062F")]
    [InlineData("\uFB01lm \uFF21\uFF22", "film ab")]
    [InlineData("\u0130zmir", "izmir")]
    [InlineData("", "")]
    public void Normalizes(string typed, string expected)
    {
        Assert.Equal(expected, SearchText.Normalize(typed));
    }

    [Theory(DisplayName = "M2 F1 normalising a search text twice changes nothing")]
    [InlineData("\u00C9t\u00E9 \u1F82 \uFDFA \u01C4")]
    [InlineData("\u0390\u1E9B\u0323")]
    public void IsIdempotent(string typed)
    {
        var once = SearchText.Normalize(typed);

        Assert.Equal(once, SearchText.Normalize(once));
    }

    [Fact(DisplayName = "M2 F1 an unpaired surrogate or a noncharacter does not make the normaliser throw")]
    public void NeverThrows()
    {
        Assert.Equal("a\uFFFDb", SearchText.Normalize("A\uD800b"));
        Assert.Equal("a\uFFFEe", SearchText.Normalize("A\uFFFE\u00E9"));
    }

    [Fact(DisplayName = "M2 F1 a search text joins the fields that have a value, and no term matches across two of them")]
    public void JoinsFields()
    {
        var text = SearchText.Of("Atlas", null, " ", "Caf\u00E9");

        Assert.Equal("atlas\ncafe", text);
        Assert.True(UnicodeText.HasInvalidLineCharacter(SearchText.FieldSeparator.ToString()));
    }

    [Fact(DisplayName = "M2 F1 a long run of combining marks is normalised in linear time")]
    public void LongRunOfMarks()
    {
        Assert.Equal("a", SearchText.Normalize("a" + new string('\u0301', 200_000)));
    }
}
