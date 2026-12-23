using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// QA additions for AT-M1-19 (ADR-0004, ADR-0007): a link that points at another company's account is never followed
/// (there is no database FK from <c>connect.external_links.alias_object_id</c> to <c>crm.accounts</c>, so the CRM port's
/// company filter is the only guard), and a stale worker that lost its lease writes nothing, including the watermark and
/// its own counters (fencing inside the page transaction). Real PostgreSQL 18.
/// </summary>
public sealed class SyncIsolationAndFencingQaTests
{
    private readonly PostgresFixture _db;

    public SyncIsolationAndFencingQaTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 a link to another company's account is never followed and that account is untouched")]
    public async Task ALinkToAnotherCompanysAccountIsNeverFollowed()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var otherCompany = await TestData.CompanyAsync(_db.App());
        var foreignAccount = await TestData.AccountAsync(_db.App(), otherCompany, "FOREIGN-1");
        await Sql.ExecAsync(
            _db.App(),
            """
            INSERT INTO connect.external_links (id, company_id, connection_id, object_type, external_id, alias_object_id, created_at, updated_at)
            VALUES (@id, @company, @connection, 'customers', 'C0001', @account, now(), now())
            """,
            ("id", Guid.CreateVersion7()),
            ("company", h.CompanyId),
            ("connection", connection),
            ("account", foreignAccount));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0001", dead.ExternalId);
        Assert.Equal("linked-account-missing", dead.Reason);
        Assert.Equal("Client test", await Sql.ScalarAsync<string>(_db.App(), "SELECT name FROM crm.accounts WHERE id = @id", ("id", foreignAccount)));
        Assert.Equal("manual", await Sql.ScalarAsync<string>(_db.App(), "SELECT source FROM crm.accounts WHERE id = @id", ("id", foreignAccount)));
        Assert.Equal(0L, await Sql.ScalarAsync<long>(
            _db.AuditReader(), "SELECT count(*) FROM core.audit_events WHERE company_id = @c", ("c", otherCompany)));
    }

    [Fact(DisplayName = "AT-M1-19 stale worker that lost its lease does not move the watermark or its counters")]
    public async Task StaleWorkerThatLostItsLeaseDoesNotMoveTheWatermark()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();

        // The held call must outlast every real-time wait below (review L-1, T06 handover §8): with the harness default
        // CallTimeout of 5 s a slow machine would time the held attempt out and the policy would retry an unheld call,
        // changing the scenario. The per-attempt timeout runs on the real clock (ManualClock does not override timers),
        // so advancing the manual clock past the lease below does not fire it. The lease must outlive a fully retried
        // call (ConnectRuntimeOptions.Validate).
        h.Options.CallTimeout = TimeSpan.FromMinutes(2);
        h.Options.LeaseDuration = TimeSpan.FromMinutes(7);
        var stalled = new TaskCompletionSource();
        h.Erp.Faults.HoldCalls[2] = stalled.Task;

        // Run A commits page 1 (C0001..C0005), then stalls on its second ERP call.
        var runA = h.RunAsync(connection);
        await WaitUntilAsync(() => h.Erp.CallCount >= 2);
        h.Clock.Advance(h.Options.LeaseDuration + TimeSpan.FromSeconds(1));
        var runB = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", runB.Status);
        var watermarkAfterB = await h.WatermarkAsync(connection);
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", watermarkAfterB);

        // A wakes up with page 2 (C0006..C0010): without fencing it would rewind the watermark to C0010.
        stalled.SetResult();
        var resultA = Assert.IsType<SyncRunFinished>(await runA).Run;

        Assert.Equal("interrupted", resultA.Status);
        Assert.Equal(5, resultA.RecordsRead);
        Assert.Equal(watermarkAfterB, await h.WatermarkAsync(connection));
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
