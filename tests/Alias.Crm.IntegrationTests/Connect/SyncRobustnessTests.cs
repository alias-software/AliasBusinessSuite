using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 1 (T06a): hostile or malformed ERP data must become dead letters, never a page failure that blocks the
/// watermark forever (M-1); dead-letter payloads survive key collisions (F3). Real PostgreSQL 18.
/// </summary>
public sealed class SyncRobustnessTests
{
    private readonly PostgresFixture _db;

    public SyncRobustnessTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 NUL in a name or an external id is dead lettered and the watermark advances")]
    public async Task NulInANameOrAnExternalIdIsDeadLetteredAndTheWatermarkAdvances()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0003", MockErp.Fields.Name, "Client\0fictif", MockErp.FixtureBase.AddMinutes(3));
        h.Erp.SetCustomer(MockCustomer.Create("C\0NUL", MockErp.FixtureBase.AddMinutes(6), "Client fictif NUL"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(2, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 2, run.RecordsCreated);
        var dead = await h.DeadLettersAsync();
        Assert.Equal(2, dead.Count);
        Assert.All(dead, d => Assert.Equal("invalid:control-character", d.Reason));
        Assert.Contains(dead, d => d.ExternalId == "C0003");
        Assert.Contains(dead, d => d.ExternalId == "C�NUL");
        Assert.All(dead, d => Assert.DoesNotContain("\\u0000", d.Payload, StringComparison.Ordinal));
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));

        // The next run is not blocked by them.
        var next = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", next.Status);
    }

    [Fact(DisplayName = "AT-M1-11 credential shorter than the minimum fails the run without calling the erp or naming it")]
    public async Task CredentialShorterThanTheMinimumFailsTheRun()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.ResolvedCredentialOverride = "Qz7#k";

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("minimum length (8)", run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Qz7#k", run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Qz7#k", h.Logs.AllText, StringComparison.Ordinal);
        Assert.Equal(0, h.Erp.CallCount);
    }

    [Fact(DisplayName = "AT-M1-19 dead letter payload tolerates field keys that collide after cleaning")]
    public async Task DeadLetterPayloadToleratesFieldKeysThatCollideAfterCleaning()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        fields.Add(MockErp.Fields.Name, "Client fictif clés");
        fields.Add("k\u0001", "un");
        fields.Add("k\u0002", "deux");
        h.Erp.SetCustomer(new MockCustomer("K0001", MockErp.FixtureBase.AddMinutes(30), fields));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        using var payload = JsonDocument.Parse(dead.Payload!);
        var stored = payload.RootElement.GetProperty("fields");
        Assert.Equal("un", stored.GetProperty("k�").GetString());
        Assert.Equal("deux", stored.GetProperty("k�#2").GetString());
    }

    [Fact(DisplayName = "AT-M1-19 a database integrity error on one record rolls back to its savepoint and dead letters it")]
    public async Task ADatabaseIntegrityErrorOnOneRecordRollsBackToItsSavepoint()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Audit.DuplicateIdOnCall = 3; // C0003's audit insert raises 23505 after its account insert.

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0003", dead.ExternalId);
        Assert.Equal("database:23505", dead.Reason);
        // The account insert of C0003 was rolled back with its savepoint; the rest of the page committed.
        Assert.Equal(h.Erp.Customers.Count - 1, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count - 1, await h.LinkCountAsync(connection));
        Assert.Equal(h.Erp.Customers.Count - 1, (await h.AuditEventsAsync()).Count);
        Assert.Equal(0, await Sql.ScalarAsync<long>(
            _db.App(), "SELECT count(*) FROM crm.accounts WHERE company_id = @c AND code = 'MOCK-0003'", ("c", h.CompanyId)));

        // The next run picks it up (overlap is not enough: C0003 is before the watermark, so it needs a new change).
        h.Erp.Change("C0003", MockErp.Fields.Phone, "+212 5 00 00 00 03", MockErp.FixtureBase.AddMinutes(40));
        var next = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", next.Status);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-19 a cancelled run is interrupted, rethrows and the next run resumes without duplicates")]
    public async Task ACancelledRunIsInterruptedRethrowsAndTheNextRunResumesWithoutDuplicates()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.CallTimeout = TimeSpan.FromMinutes(2); // the held call must outlast every wait below (review L-1)
        h.Options.LeaseDuration = TimeSpan.FromMinutes(7);
        var stalled = new TaskCompletionSource();
        h.Erp.Faults.HoldCalls[2] = stalled.Task;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Page 1 commits, then the run waits on its second ERP call and is cancelled there.
        var runA = h.RunAsync(connection, cancellation.Token);
        await WaitUntilAsync(() => h.Erp.CallCount >= 2);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runA);

        const string Run = "FROM connect.sync_runs WHERE connection_id = @k";
        Assert.Equal("interrupted", await Sql.ScalarAsync<string>(_db.App(), "SELECT status " + Run, ("k", connection)));
        Assert.True(await Sql.ScalarAsync<bool>(_db.App(), "SELECT finished_at IS NOT NULL " + Run, ("k", connection)));
        Assert.Equal("Cancelled by the caller.", await Sql.ScalarAsync<string>(_db.App(), "SELECT error_summary " + Run, ("k", connection)));
        Assert.Equal(5, await Sql.ScalarAsync<int>(_db.App(), "SELECT records_created " + Run, ("k", connection)));
        Assert.Equal(5, await h.AccountCountAsync());

        var next = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", next.Status);
        Assert.Equal(h.Erp.Customers.Count - 5, next.RecordsCreated);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, await h.LinkCountAsync(connection));
        Assert.Equal(h.Erp.Customers.Count, (await h.AuditEventsAsync()).Count);
        stalled.SetResult();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached within 30 s");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }
}
