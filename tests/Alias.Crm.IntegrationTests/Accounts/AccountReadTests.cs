using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// AT-M1-05: get and list in company A return only A's rows; page and pageSize limits and defaults; search by name or code,
/// case-insensitive, with <c>%</c>, <c>_</c> and <c>\</c> literal; order name then id; a page past the end. Accounts are
/// seeded directly in fresh companies, so every expectation is exact. Real host, PostgreSQL 18.
/// </summary>
public sealed class AccountReadTests
{
    private readonly PostgresFixture _db;

    public AccountReadTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-05 get by id in A returns the account; the list in A returns only A's accounts")]
    public async Task GetAndListReturnOnlyCompanyRows()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var other = await TestData.CompanyAsync(_db.App());
        var mine = await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Un", "A-1");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Deux");
        await AccountsApi.SeedAccountAsync(_db.App(), other, "Autre Société", "A-1");

        using (var get = await AccountsApi.GetAsync(s.Client, s.Company, mine))
        using (var json = await Api.AssertOkJsonAsync(get))
        {
            AccountsApi.AssertExactProperties(json.RootElement, AccountsContract.AccountFields);
            Assert.Equal(mine, json.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("Atlas Un", json.RootElement.GetProperty("name").GetString());
            Assert.Equal("A-1", json.RootElement.GetProperty("code").GetString());
        }

        using var list = await AccountsApi.ListAsync(s.Client, s.Company);
        using var page = await Api.AssertOkJsonAsync(list);
        AccountsApi.AssertExactProperties(page.RootElement, AccountsContract.ListFields);
        Assert.Equal(2, page.RootElement.GetProperty("totalCount").GetInt32());
        var names = Names(page);
        Assert.Equal("Atlas Deux|Atlas Un", string.Join("|", names));
        Assert.All(page.RootElement.GetProperty("items").EnumerateArray(), item => AccountsApi.AssertExactProperties(item, AccountsContract.AccountFields));
    }

    [Fact(DisplayName = "AT-M1-05 the list defaults to page 1 and pageSize 25, echoed, with the true totalCount")]
    public async Task ListDefaults()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        for (var i = 0; i < AccountsContract.DefaultPageSize + 1; i++)
        {
            await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Compte " + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture));
        }

        using var first = await AccountsApi.ListAsync(s.Client, s.Company);
        using var firstJson = await Api.AssertOkJsonAsync(first);
        Assert.Equal(1, firstJson.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(AccountsContract.DefaultPageSize, firstJson.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(AccountsContract.DefaultPageSize + 1, firstJson.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(AccountsContract.DefaultPageSize, firstJson.RootElement.GetProperty("items").GetArrayLength());

        using var second = await AccountsApi.ListAsync(s.Client, s.Company, "?page=2");
        using var secondJson = await Api.AssertOkJsonAsync(second);
        Assert.Equal(2, secondJson.RootElement.GetProperty("page").GetInt32());
        Assert.Equal("Compte 025", string.Join("|", Names(secondJson)));
    }

    [Theory(DisplayName = "AT-M1-05 pageSize 1 and 100 are accepted and echoed")]
    [InlineData(AccountsContract.PageSizeMin)]
    [InlineData(AccountsContract.PageSizeMax)]
    public async Task PageSizeBoundsAreAccepted(int pageSize)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Un");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Deux");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?pageSize=" + pageSize.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(pageSize, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(Math.Min(pageSize, 2), json.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact(DisplayName = "AT-M1-05 pageSize 101 returns 400 and page 0 returns 400")]
    public async Task PaginationLimitsAreEnforced()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using (var tooBig = await AccountsApi.ListAsync(s.Client, s.Company, "?pageSize=101"))
        {
            using var problem = await AccountsApi.AssertValidationAsync(tooBig, new FieldError("pageSize", AccountsContract.FieldKeys.PageSize));
        }

        using var zero = await AccountsApi.ListAsync(s.Client, s.Company, "?page=0");
        using var zeroProblem = await AccountsApi.AssertValidationAsync(zero, new FieldError("page", AccountsContract.FieldKeys.Page));
    }

    [Fact(DisplayName = "AT-M1-05 a page past the end returns 200 with empty items and the true totalCount")]
    public async Task PagePastTheEnd()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Un");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Deux");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Trois");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?page=9&pageSize=2");

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(9, json.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(3, json.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact(DisplayName = "AT-M1-05 the list is ordered by name, then id")]
    public async Task ListIsOrderedByNameThenId()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        // Fresh ids for this test (the table is shared): one random prefix, last hex digit 0 then 1, so low < high.
        var tail = Guid.NewGuid().ToString("N")[..11];
        var low = Guid.Parse("019b0000-0000-7000-8000-" + tail + "0");
        var high = Guid.Parse("019b0000-0000-7000-8000-" + tail + "1");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Charlie");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Bravo", id: high);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Alpha");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Bravo", id: low);

        using var response = await AccountsApi.ListAsync(s.Client, s.Company);

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal("Alpha|Bravo|Bravo|Charlie", string.Join("|", Names(json)));
        var ids = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(low, ids[1]);
        Assert.Equal(high, ids[2]);
    }

    [Theory(DisplayName = "AT-M1-05 search matches name or code as a case-insensitive substring, trimmed")]
    [InlineData("atlas", new[] { "ATLAS Négoce", "Société Atlas" })]
    [InlineData("  négoce  ", new[] { "ATLAS Négoce" })]
    [InlineData("cli-00", new[] { "Oasis Distribution", "Société Atlas" })]
    [InlineData("CLI-0042", new[] { "Oasis Distribution" })]
    [InlineData("introuvable", new string[0])]
    public async Task SearchByNameOrCode(string search, string[] expected)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "ATLAS Négoce", "N-1");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Société Atlas", "cli-0007");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Oasis Distribution", "CLI-0042");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Medina Services");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(search));

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(expected, Names(json));
        Assert.Equal(expected.Length, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Theory(DisplayName = "AT-M1-05 percent, underscore and backslash in the search are literals")]
    [InlineData("100%", new[] { "Bio 100% Naturel" })]
    [InlineData("%", new[] { "Bio 100% Naturel" })]
    [InlineData("a_b", new[] { "Lot a_b" })]
    [InlineData("_", new[] { "Lot a_b" })]
    [InlineData("\\", new[] { "Chemin C:\\Atlas" })]
    [InlineData("C:\\A", new[] { "Chemin C:\\Atlas" })]
    public async Task SearchWildcardsAreLiterals(string search, string[] expected)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Bio 100% Naturel");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Bio 1000 Naturel");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Lot a_b");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Lot axb");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Chemin C:\\Atlas");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Chemin C:Atlas");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(search));

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(expected, Names(json));
    }

    [Fact(DisplayName = "AT-M1-05 a search of exactly 100 characters is accepted")]
    public async Task SearchAtTheLimitIsAccepted()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + new string('s', AccountsContract.SearchMax));

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(0, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact(DisplayName = "AT-M1-05 the search never returns another company's account")]
    public async Task SearchStaysInTheCompany()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var other = await TestData.CompanyAsync(_db.App());
        await AccountsApi.SeedAccountAsync(_db.App(), other, "Atlas Étranger", "ETR-1");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Local", "LOC-1");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=atlas");

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal("Atlas Local", string.Join("|", Names(json)));
        Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    private static List<string> Names(JsonDocument page) =>
        page.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToList();
}
