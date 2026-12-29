using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// T05 security review L-1 / code review L-6 through the API and the Connect port: format characters in the create body, the
/// search and ERP records (the rules themselves: <c>AccountFormatCharacterTests</c>).
/// </summary>
public sealed class AccountFormatCharacterApiTests
{
    private readonly PostgresFixture _db;

    public AccountFormatCharacterApiTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 the create refuses format characters, and an invisible name is required")]
    public async Task CreateRefusesFormatCharacters()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var body = AccountsApi.Body("\u200D\u200D")
            .With("code", "CLI\u200B01")
            .With("email", "achats\u2060@atlas.example")
            .With("phone", "0522\U000E000100")
            .With("city", "Ra\u202Ebat");

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, body);

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError("name", AccountsContract.FieldKeys.Required),
            new FieldError("code", AccountsContract.FieldKeys.InvalidCharacters),
            new FieldError("email", AccountsContract.FieldKeys.InvalidCharacters),
            new FieldError("phone", AccountsContract.FieldKeys.InvalidCharacters),
            new FieldError("city", AccountsContract.FieldKeys.InvalidCharacters));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 the create stores a phone without its bidirectional controls and keeps a joiner in the name")]
    public async Task CreateStoresTheNormalisedPhone()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        const string Name = "\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645";

        using var response = await AccountsApi.CreateAsync(
            s.Client, s.Company, AccountsApi.Body(Name).With("phone", "\u202A+212 522 00 00 00\u202C"));

        var created = await AccountsApi.AssertCreatedAsync(response);
        created.Body.Dispose();
        var row = await AccountsApi.AccountAsync(_db.App(), created.Id);
        Assert.Equal((Name, "+212 522 00 00 00"), (row!.Name, row.Phone));
    }

    [Theory(DisplayName = "AT-M1-05 T05 L-1 a search with a format character that names do not allow is 400")]
    [InlineData("At\u200Blas")]
    [InlineData("At\u202Elas")]
    [InlineData("At\u2028las")]
    [InlineData("At\U000E0001las")]
    public async Task SearchRefusesFormatCharacters(string search)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(search));

        using var problem = await AccountsApi.AssertValidationAsync(response, new FieldError("search", AccountsContract.FieldKeys.InvalidCharacters));
    }

    [Fact(DisplayName = "AT-M1-05 T05 L-1 a search with a joiner finds the name that holds it")]
    public async Task SearchFindsNamesWithJoiners()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString("\u06CC\u200C\u062E"));

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 the CRM port rejects a zero-width space in a code with the control-character reason")]
    public async Task PortRejectsFormatCharacterInCode()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Code, "C\u200B0009", MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal("invalid:control-character", Assert.Single(await h.DeadLettersAsync()).Reason);
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-1 the CRM port stores an ERP phone without its bidirectional controls")]
    public async Task PortStripsBidiControlsFromPhone()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Phone, "\u202A+212 522 00 00 09\u202C", MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        var account = await h.LinkedAccountAsync(connection, "C0009");
        Assert.Equal("+212 522 00 00 09", (await AccountsApi.AccountAsync(_db.App(), account))!.Phone);
    }
}
