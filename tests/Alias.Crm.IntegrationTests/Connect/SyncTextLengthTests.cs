using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 4 (T06a L-B): the CRM port counts text lengths the way PostgreSQL does (<c>char_length</c> and
/// <c>varchar(n)</c> count code points, not UTF-16 units), so a character outside the Basic Multilingual Plane (emoji,
/// CJK Extension B) is a validation rejection rather than a database error, and never trips the systemic rule.
/// Real PostgreSQL 18.
/// </summary>
public sealed class SyncTextLengthTests
{
    /// <summary>U+20000 (CJK Extension B): one code point, two UTF-16 units.</summary>
    private const string Astral = "\U00020000";

    private readonly PostgresFixture _db;

    public SyncTextLengthTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 an account name of a single astral character is a validation rejection, not a database error")]
    public async Task AnAccountNameOfASingleAstralCharacterIsAValidationRejection()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.SetCustomer(MockCustomer.Create("A0001", MockErp.FixtureBase.AddMinutes(13), Astral));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 1, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("A0001", dead.ExternalId);
        Assert.Equal("invalid:name:length", dead.Reason);
    }

    [Fact(DisplayName = "AT-M1-19 a page of two astral-character names is dead lettered and does not trip the systemic rule")]
    public async Task APageOfTwoAstralCharacterNamesDoesNotTripTheSystemicRule()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // Older than every fixture record and a page size of 2: the first page is made of these two records only.
        h.Options.PageSize = 2;
        h.Erp.SetCustomer(MockCustomer.Create("A0002", MockErp.FixtureBase, Astral));
        h.Erp.SetCustomer(MockCustomer.Create("A0003", MockErp.FixtureBase, " " + Astral + " "));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(h.Erp.Customers.Count, run.RecordsRead);
        Assert.Equal(2, run.RecordsFailed);
        var dead = await h.DeadLettersAsync();
        Assert.Equal(["A0002", "A0003"], dead.Select(d => d.ExternalId));
        Assert.All(dead, d => Assert.Equal("invalid:name:length", d.Reason));
        Assert.Equal(h.Erp.Customers.Count - 2, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-19 names and cities at their maximum length in astral characters are accepted")]
    public async Task NamesAndCitiesAtTheirMaximumLengthInAstralCharactersAreAccepted()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var name = string.Concat(Enumerable.Repeat(Astral, 200));
        var city = string.Concat(Enumerable.Repeat(Astral, 100));
        h.Erp.SetCustomer(MockCustomer.Create("A0004", MockErp.FixtureBase.AddMinutes(13), name, city: city));
        h.Erp.SetCustomer(MockCustomer.Create("A0005", MockErp.FixtureBase.AddMinutes(13), name + Astral));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(h.Erp.Customers.Count - 1, run.RecordsCreated);
        var account = await h.LinkedAccountAsync(connection, "A0004");
        Assert.Equal(name, await h.AccountFieldAsync(account, "name"));
        Assert.Equal(city, await h.AccountFieldAsync(account, "city"));
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("A0005", dead.ExternalId);
        Assert.Equal("invalid:name:length", dead.Reason);
    }
}
