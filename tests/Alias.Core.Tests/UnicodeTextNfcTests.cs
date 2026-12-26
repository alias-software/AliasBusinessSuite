using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>D-40: <see cref="UnicodeText.ToNfc"/> gives what PostgreSQL <c>normalize()</c> gives, and never throws.</summary>
public sealed class UnicodeTextNfcTests
{
    [Theory(DisplayName = "D-40 ToNfc composes, keeps the case and leaves the text around U+FFFE in NFC")]
    [InlineData("", "")]
    [InlineData("Cli-1", "Cli-1")]
    [InlineData("E\u0301e\u0301", "\u00C9\u00E9")]
    [InlineData("\uFF21\u00DF", "\uFF21\u00DF")]
    [InlineData("e\u0301\uFFFEe\u0301\uFFFE", "\u00E9\uFFFE\u00E9\uFFFE")]
    [InlineData("\U00010400e\u0301", "\U00010400\u00E9")]
    public void Composes(string value, string expected) => Assert.Equal(expected, UnicodeText.ToNfc(value));

    [Theory(DisplayName = "D-40 ToNfc returns a text with an unpaired surrogate unchanged")]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void UnpairedSurrogateIsLeftAlone(int unit)
    {
        var value = "e\u0301" + (char)unit;

        Assert.Equal(value, UnicodeText.ToNfc(value));
    }
}
