using Alias.Crm.Accounts;

namespace Alias.Crm.Tests.Accounts;

/// <summary>D-40: a code that cannot fit is not normalised, and is still refused for its length.</summary>
public sealed class CodeLengthBoundTests
{
    [Fact(DisplayName = "AT-M1-04 D-40 30 letters in their longest decomposed form are a valid code")]
    public void LongestDecomposedCodeIsAccepted()
    {
        var sent = string.Concat(Enumerable.Repeat("\u03B1\u0313\u0300\u0345", AccountRules.CodeMax));

        var normalized = AccountRules.Normalize(new AccountInput("Atlas", Code: sent));

        Assert.Equal(new string('\u1F82', AccountRules.CodeMax), normalized.Code);
        Assert.Empty(AccountRules.Validate(normalized));
    }

    [Theory(DisplayName = "AT-M1-04 D-40 a code that is too long to be normalised is trimmed and gives max_length")]
    [InlineData(121)]
    [InlineData(30_000)]
    public void CodeThatCannotFitIsMaxLength(int marks)
    {
        var sent = string.Concat(Enumerable.Range(0, marks).Select(i => i % 2 == 0 ? "\u0301" : "\u0316"));

        var normalized = AccountRules.Normalize(new AccountInput("Atlas", Code: " " + sent + " "));

        Assert.Equal(sent, normalized.Code);
        Assert.Equal(new AccountRuleViolation("code", AccountRule.MaxLength, AccountRules.CodeMax), Assert.Single(AccountRules.Validate(normalized)));
    }
}
