using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// T05 brief item 2 (T06a review L-4): <c>CrmAccountUpsertPort</c> uses the shared account rules, so ERP records get the
/// same D-10 rules as the API — in particular the full ISO 3166-1 list instead of "any two capital letters" — while the
/// port keeps its value-free reason codes. Real Connect runtime and PostgreSQL 18.
/// </summary>
public sealed class SyncAccountRulesTests
{
    private readonly PostgresFixture _db;

    public SyncAccountRulesTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-4 the CRM port rejects a country outside ISO 3166-1 with invalid:country_code:format")]
    [InlineData("XX")]
    [InlineData("ZZ")]
    [InlineData("UK")]
    [InlineData("xk")]
    public async Task PortRejectsUnassignedCountry(string country)
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Country, country, MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0009", dead.ExternalId);
        Assert.Equal("invalid:country_code:format", dead.Reason);
    }

    [Theory(DisplayName = "AT-M1-04 T05 L-4 the CRM port accepts assigned countries (EH included) and stores them upper-case")]
    [InlineData("EH", "EH")]
    [InlineData("eh", "EH")]
    [InlineData(" fr ", "FR")]
    public async Task PortAcceptsAssignedCountry(string country, string stored)
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Country, country, MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        var account = await h.LinkedAccountAsync(connection, "C0009");
        Assert.Equal(stored, (await AccountsApi.AccountAsync(_db.App(), account))!.CountryCode);
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-4 the CRM port keeps its reason code for a code of 31 U+20000 code points")]
    public async Task PortKeepsCodeLengthReason()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Code, string.Concat(Enumerable.Repeat("\U00020000", 31)), MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal("invalid:code:length", Assert.Single(await h.DeadLettersAsync()).Reason);
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-4 the CRM port keeps its reason code for an ICE in Arabic-Indic digits")]
    public async Task PortKeepsIceReason()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Ice, "\u0660\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0660\u0660\u0660\u0660\u0668\u0669", MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal("invalid:ice:format", Assert.Single(await h.DeadLettersAsync()).Reason);
    }
}
