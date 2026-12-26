using System.Globalization;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// D-40 for ERP records: a code that exists in another case is treated exactly as an identical code (<c>conflict:code</c>,
/// dead letter, the run goes on), and a linked account may change the case of its own code. Real Connect runtime.
/// </summary>
public sealed class SyncAccountCodeCaseTests
{
    private readonly PostgresFixture _db;

    public SyncAccountCodeCaseTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-19 D-40 an ERP record whose code exists in another case or normalisation is dead lettered as conflict:code")]
    [InlineData("MOCK-0001", "MOCK-0001")] // the reference: identical codes, already so before D-40
    [InlineData("mock-0001", "MOCK-0001")]
    [InlineData("\u00E91", "\u00C91")]
    [InlineData("\u00C91", "e\u03011")]
    public async Task OtherCaseIsAConflict(string existing, string incoming)
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var manual = await TestData.AccountAsync(_db.App(), h.CompanyId, existing);
        h.Erp.Change("C0001", MockErp.Fields.Code, incoming, MockErp.FixtureBase.AddMinutes(1));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 1, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0001", dead.ExternalId);
        Assert.Equal("conflict:code", dead.Reason);
        Assert.Equal(existing, await h.AccountFieldAsync(manual, "code"));
        Assert.Equal("Client test", await h.AccountFieldAsync(manual, "name"));
    }

    [Fact(DisplayName = "AT-M1-19 D-40 of two new ERP records whose codes differ only by case, the second is dead lettered")]
    public async Task TwoNewRecordsInOneRun()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0002", MockErp.Fields.Code, "mock-0001", MockErp.FixtureBase.AddMinutes(2));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0002", dead.ExternalId);
        Assert.Equal("conflict:code", dead.Reason);
        Assert.Equal("MOCK-0001", await h.AccountFieldAsync(await h.LinkedAccountAsync(connection, "C0001"), "code"));
    }

    [Fact(DisplayName = "AT-M1-19 D-40 a linked account cannot take another account's code in another case")]
    public async Task UpdateToAnotherAccountsCodeIsAConflict()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await h.RunToEndAsync(connection);
        h.Erp.Change("C0003", MockErp.Fields.Code, "mock-0004", MockErp.FixtureBase.AddHours(1));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal("conflict:code", Assert.Single(await h.DeadLettersAsync()).Reason);
        Assert.Equal("MOCK-0003", await h.AccountFieldAsync(await h.LinkedAccountAsync(connection, "C0003"), "code"));
        Assert.DoesNotContain(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
    }

    [Fact(DisplayName = "AT-M1-11 D-40 a linked account may change only the case of its own code: updated and audited before and after")]
    public async Task OwnCodeMayBeRecased()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await h.RunToEndAsync(connection);
        var account = await h.LinkedAccountAsync(connection, "C0003");
        h.Erp.Change("C0003", MockErp.Fields.Code, "Mock-0003", MockErp.FixtureBase.AddHours(1));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(1, run.RecordsUpdated);
        Assert.Empty(await h.DeadLettersAsync());
        Assert.Equal("Mock-0003", await h.AccountFieldAsync(account, "code"));
        var updated = Assert.Single(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
        Assert.Equal(account.ToString("D"), updated.ObjectId);
        Assert.Equal("system:connect", updated.Actor);
        var code = updated.Changes!.RootElement.GetProperty("code");
        Assert.Equal("MOCK-0003", code.GetProperty("before").GetString());
        Assert.Equal("Mock-0003", code.GetProperty("after").GetString());
        Assert.Single(updated.Changes.RootElement.EnumerateObject());
    }

    [Fact(DisplayName = "AT-M1-11 D-40 an ERP code is stored in NFC, and the same code sent decomposed later is not a change")]
    public async Task DecomposedCodeIsNotAChange()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0003", MockErp.Fields.Code, "E\u0301T\u00C9-3", MockErp.FixtureBase.AddMinutes(3));
        await h.RunToEndAsync(connection);
        var account = await h.LinkedAccountAsync(connection, "C0003");
        Assert.Equal("\u00C9T\u00C9-3", await h.AccountFieldAsync(account, "code"));
        h.Erp.Change("C0003", MockErp.Fields.Code, "\u00C9TE\u0301-3", MockErp.FixtureBase.AddHours(1));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(0, run.RecordsUpdated);
        Assert.DoesNotContain(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
    }

    [Fact(DisplayName = "AT-M1-19 D-40 the sync refuses exactly the codes the database refuses, always as conflict:code")]
    public async Task SyncAndDatabaseAgree()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var customers = h.Erp.Customers;
        Assert.True(customers.Count >= AccountCodeCases.Ambiguous.Count, "the fixture has too few customers");
        var expected = new List<string>();
        for (var i = 0; i < AccountCodeCases.Ambiguous.Count; i++)
        {
            var (_, first, second) = AccountCodeCases.Ambiguous[i];
            var customer = customers[i];

            // The number keeps the pairs apart inside one company.
            var number = i.ToString(CultureInfo.InvariantCulture) + "-";
            await TestData.AccountAsync(_db.App(), h.CompanyId, number + first);
            h.Erp.Change(customer.ExternalId, MockErp.Fields.Code, number + second, customer.ChangedAt);
            if (await AccountCodeCases.DatabaseRefusesAsync(_db.App(), number + first, number + second))
            {
                expected.Add(customer.ExternalId + " conflict:code");
            }
        }

        await h.RunToEndAsync(connection);

        var actual = (await h.DeadLettersAsync()).Select(d => d.ExternalId + " " + d.Reason);
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }
}
