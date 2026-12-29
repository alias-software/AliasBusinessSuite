using System.Diagnostics;
using Alias.Connect.Abstractions.Accounts;
using Alias.Core.Domain;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// T04 brief item 7, moved to T06b: the production <see cref="IConnectAuditPort"/> over the T04 audit writer, as registered by
/// the CRM host.
/// </summary>
public sealed class ConnectAuditPortTests
{
    private readonly PostgresFixture _db;

    public ConnectAuditPortTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-08 AT-M1-11 the Connect audit port writes in the given transaction as system:connect, run id as correlation id, email and phone without values")]
    public async Task WritesInTheGivenTransaction()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var record = Record(company);
        using var activity = new Activity("t06b-ambient").Start(); // its trace id must not replace the run id

        await RecordAsync(record, commit: true);

        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), companyId: company));
        Assert.Equal(AuditContract.SystemConnectActor, row.ActorDisplay);
        Assert.Null(row.ActorId);
        Assert.Null(row.ClientIp);
        Assert.Equal(record.Action, row.Action);
        Assert.Equal(record.ObjectType, row.ObjectType);
        Assert.Equal(record.ObjectId.ToString("D"), row.ObjectId);
        Assert.Equal("success", row.Outcome);
        Assert.Equal(record.CorrelationId, row.CorrelationId);
        var changes = AuditData.ParseObject(row.Changes);
        Assert.Equal("Avant", changes.GetProperty("name").GetProperty("before").GetString());
        Assert.Equal("Après", changes.GetProperty("name").GetProperty("after").GetString());
        foreach (var personal in new[] { "email", "phone" })
        {
            var property = Assert.Single(changes.GetProperty(personal).EnumerateObject());
            Assert.Equal("changed", property.Name);
            Assert.True(property.Value.GetBoolean());
        }

        Assert.DoesNotContain("t06b-", row.Changes, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 AT-M1-11 a Connect audit row is gone when the given transaction rolls back")]
    public async Task RollsBackWithTheTransaction()
    {
        var company = await TestData.CompanyAsync(_db.App());

        await RecordAsync(Record(company), commit: false);

        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), companyId: company));
    }

    [Fact(DisplayName = "AT-M1-11 the T06a runtime tests write their audit rows through the production Connect audit port")]
    public async Task HarnessUsesTheProductionPort()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);

        Assert.True(h.Audit.UsesProductionPort, $"{ConnectContract.AuditPortType}(IAuditWriter) does not exist: the harness uses its stand-in");
        await h.RunToEndAsync(await h.ConnectionAsync());
        Assert.Equal(h.Erp.Customers.Count, (await h.AuditEventsAsync()).Count);
    }

    private static ConnectAuditRecord Record(Guid company)
    {
        var changes = new Dictionary<string, ConnectFieldChange>(StringComparer.Ordinal);
        changes.Add("name", new ConnectFieldChange("Avant", "Après", AuditFieldClassification.Plain));
        changes.Add("email", new ConnectFieldChange(null, "t06b-mail@mock-erp.example", AuditFieldClassification.Personal));
        changes.Add("phone", new ConnectFieldChange("t06b-tel-1", "t06b-tel-2", AuditFieldClassification.Personal));
        return new ConnectAuditRecord(
            company, "crm.account.updated", "crm.account", Guid.CreateVersion7(), Guid.CreateVersion7().ToString("D"), changes);
    }

    private async Task RecordAsync(ConnectAuditRecord record, bool commit)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, record.CompanyId);
        var port = ConnectApi.Service<IConnectAuditPort>(scope);
        await using var connection = new NpgsqlConnection(_db.App());
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await port.RecordAsync(record, transaction, ct);
        if (commit)
        {
            await transaction.CommitAsync(ct);
        }
        else
        {
            await transaction.RollbackAsync(ct);
        }
    }
}
