using Alias.Connect.Adapters.Mock;
using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-11 at runtime level (ADR-0007): mock sync on a connection, idempotent re-run, changed record updated and
/// audited as <c>system:connect</c>, transient timeout retried, persistent failure → <c>failed</c> after 3 attempts with no
/// duplicates. Real PostgreSQL 18 (Testcontainers), runtime role <c>alias_app</c>; HTTP endpoints are T06b.
/// </summary>
public sealed class SyncRunTests
{
    private readonly PostgresFixture _db;

    public SyncRunTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-11 first run creates every fixture account and a second run creates none")]
    public async Task FirstRunCreatesEveryFixtureAccountAndASecondRunCreatesNone()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var n = h.Erp.Customers.Count;

        var first = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", first.Status);
        Assert.Equal(n, first.RecordsCreated);
        Assert.Equal(n, first.RecordsRead);
        Assert.Equal(0, first.RecordsFailed);
        Assert.NotNull(first.FinishedAt);
        Assert.Equal(TimeSpan.Zero, first.StartedAt.Offset);
        Assert.Equal(n, await h.AccountCountAsync());
        Assert.Equal(n, await h.LinkCountAsync(connection));
        Assert.Equal("erp", await h.AccountFieldAsync(await h.LinkedAccountAsync(connection, "C0001"), "source"));

        var second = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", second.Status);
        Assert.Equal(0, second.RecordsCreated);
        Assert.Equal(0, second.RecordsUpdated);
        Assert.True(second.RecordsRead >= 1, "the overlap read re-reads the records at the watermark timestamp");
        Assert.Equal(second.RecordsRead, second.RecordsSkipped);
        Assert.Equal(n, await h.AccountCountAsync());
        Assert.Equal(n, await h.LinkCountAsync(connection));
        Assert.Equal(n, (await h.AuditEventsAsync()).Count);
    }

    [Fact(DisplayName = "AT-M1-11 created accounts are audited as system connect in the same company")]
    public async Task CreatedAccountsAreAuditedAsSystemConnect()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();

        var run = await h.RunToEndAsync(connection);

        var events = await h.AuditEventsAsync();
        Assert.Equal(h.Erp.Customers.Count, events.Count);
        Assert.All(events, e =>
        {
            Assert.Equal("system:connect", e.Actor);
            Assert.Null(e.ActorId);
            Assert.Equal("crm.account.created", e.Action);
            Assert.Equal("crm.account", e.ObjectType);
            Assert.Equal("success", e.Outcome);
            Assert.Equal(run.Id.ToString(), e.CorrelationId);
        });
        var c0001 = await h.LinkedAccountAsync(connection, "C0001");
        var created = Assert.Single(events, e => e.ObjectId == c0001.ToString());
        var name = created.Changes!.RootElement.GetProperty("name");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, name.GetProperty("before").ValueKind);
        Assert.Equal("Client fictif 01 (synthétique)", name.GetProperty("after").GetString());
    }

    [Fact(DisplayName = "AT-M1-11 changed fixture record is updated and audited with before and after")]
    public async Task ChangedFixtureRecordIsUpdatedAndAuditedWithBeforeAndAfter()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await h.RunToEndAsync(connection);
        var account = await h.LinkedAccountAsync(connection, "C0003");

        h.Erp.Change("C0003", MockErp.Fields.City, "Oujda", MockErp.FixtureBase.AddHours(1));
        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(1, run.RecordsUpdated);
        Assert.Equal(0, run.RecordsCreated);
        Assert.Equal("Oujda", await h.AccountFieldAsync(account, "city"));
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        var updated = Assert.Single(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
        Assert.Equal(account.ToString(), updated.ObjectId);
        Assert.Equal("system:connect", updated.Actor);
        Assert.Equal(run.Id.ToString(), updated.CorrelationId);
        var city = updated.Changes!.RootElement.GetProperty("city");
        Assert.Equal("Fès", city.GetProperty("before").GetString());
        Assert.Equal("Oujda", city.GetProperty("after").GetString());
        Assert.Single(updated.Changes.RootElement.EnumerateObject());
    }

    [Fact(DisplayName = "AT-M1-11 one transient timeout is retried and the run succeeds")]
    public async Task OneTransientTimeoutIsRetriedAndTheRunSucceeds()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.CallTimeout = TimeSpan.FromMilliseconds(300);
        h.Erp.Faults.TimeoutOnCalls.Add(1);

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, run.RecordsCreated);
        // 3 pages of 5 (12 records) + 1 timed-out attempt.
        Assert.Equal(4, h.Erp.CallCount);
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectCallRetry", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "AT-M1-11 non cooperative timeout is enforced and retried")]
    public async Task NonCooperativeTimeoutIsEnforcedAndRetried()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.CallTimeout = TimeSpan.FromMilliseconds(300);
        h.Erp.Faults.TimeoutOnCalls.Add(2);
        h.Erp.Faults.IgnoreCancellation = true;

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-11 persistent failure fails the run after three attempts with no duplicates")]
    public async Task PersistentFailureFailsTheRunAfterThreeAttemptsWithNoDuplicates()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await h.RunToEndAsync(connection);
        var n = h.Erp.Customers.Count;
        h.Erp.Change("C0002", MockErp.Fields.City, "Meknès", MockErp.FixtureBase.AddHours(1));
        var callsBefore = h.Erp.CallCount;
        h.Erp.Faults.UnavailableFromCall = callsBefore + 1;

        var failed = await h.RunToEndAsync(connection);

        Assert.Equal("failed", failed.Status);
        Assert.Equal(3, h.Erp.CallCount - callsBefore);
        Assert.NotNull(failed.FinishedAt);
        Assert.Contains("3 attempt", failed.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(n, await h.AccountCountAsync());
        Assert.Equal(n, await h.LinkCountAsync(connection));
        Assert.Equal("Rabat", await h.AccountFieldAsync(await h.LinkedAccountAsync(connection, "C0002"), "city"));

        // Recovery: the next run applies the pending change, still without duplicates.
        h.Erp.Faults.UnavailableFromCall = null;
        var recovered = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", recovered.Status);
        Assert.Equal(1, recovered.RecordsUpdated);
        Assert.Equal(n, await h.AccountCountAsync());
        Assert.Equal("Meknès", await h.AccountFieldAsync(await h.LinkedAccountAsync(connection, "C0002"), "city"));
    }

    [Fact(DisplayName = "AT-M1-11 persistent failure on the first run creates nothing")]
    public async Task PersistentFailureOnTheFirstRunCreatesNothing()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Faults.UnavailableFromCall = 1;

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Equal(3, h.Erp.CallCount);
        Assert.Equal(0, await h.AccountCountAsync());
        Assert.Null(await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-11 wrong credential fails the run at once without retry")]
    public async Task WrongCredentialFailsTheRunAtOnceWithoutRetry()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.ResolvedCredentialOverride = "wrong-" + h.Credential;

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Equal(1, h.Erp.CallCount);
        Assert.Contains("non-transient", run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain(h.ResolvedCredentialOverride, run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain(h.ResolvedCredentialOverride, h.Logs.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain(h.ResolvedCredentialOverride, await h.DumpCompanyRowsAsync(), StringComparison.Ordinal);
        Assert.Equal(0, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-11 unresolvable credential reference fails the run without calling the ERP")]
    public async Task UnresolvableCredentialReferenceFailsTheRunWithoutCallingTheErp()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await Sql.ExecAsync(
            _db.App(),
            "UPDATE connect.connections SET secret_reference = 'env:ALIAS_SEED_PASSWORD' WHERE id = @id",
            ("id", connection));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("credential reference", run.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(0, h.Erp.CallCount);
    }
}
