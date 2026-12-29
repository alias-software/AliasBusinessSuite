using System.Text.RegularExpressions;
using Alias.Core.AspNetCore.Http;
using Alias.Crm.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>D-40: how the account search treats a text that is, or is not, in NFC.</summary>
public sealed class SearchNormalisationTests
{
    private const string Decomposed = "\u03B1\u0313\u0300\u0345"; // U+1F82

    private readonly PostgresFixture _db;

    public SearchNormalisationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-05 D-40 the search compares a name twice only when the text typed is not in NFC")]
    [InlineData("\u00E9t\u00E9", "\u00E9t\u00E9", 2)]
    [InlineData("e\u0301te\u0301", "\u00E9t\u00E9", 3)]
    public async Task SecondNamePatternOnlyWhenNeeded(string typed, string nfc, int comparisons)
    {
        var options = (DbContextOptionsBuilder<CrmDbContext>)CrmDbContext.Configure(new DbContextOptionsBuilder<CrmDbContext>(), _db.App());
        await using var db = new CrmDbContext(options.Options);

        var sql = db.Accounts.Matching(new SearchTerm(typed, nfc)).ToQueryString();

        Assert.Equal(comparisons, Regex.Count(sql, " ILIKE "));
    }

    [Fact(DisplayName = "AT-M1-05 D-40 a search of 100 letters is accepted in its longest decomposed form, and refused beyond it")]
    public async Task LimitCountsTheNfcForm()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var name = new string('\u1F82', AccountsContract.SearchMax);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, name);
        var typed = AccountsApi.Repeat(Decomposed, AccountsContract.SearchMax);

        using var accepted = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(typed));
        using var refused = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(typed + "a"));

        using (var json = await Api.AssertOkJsonAsync(accepted))
        {
            Assert.Equal(name, Assert.Single(json.RootElement.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        }

        using var problem = await AccountsApi.AssertValidationAsync(
            refused,
            new FieldError("search", AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.SearchMax));
    }
}
