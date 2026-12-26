using Alias.Connect.Adapters.Mock;
using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 2 (T06a): a hostile ERP must not stall a connection — poison ids in the watermark (T06a-1), streams
/// that never let the watermark move (T06a-2), lone surrogates (T06a-3), systemic database errors (T06a-5) and
/// repeated dead letters (T06a-L3). Real PostgreSQL 18.
/// </summary>
public sealed class SyncStallTests
{
    private readonly PostgresFixture _db;

    public SyncStallTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 a poison id last in a page never reaches the watermark")]
    public async Task APoisonIdLastInAPageNeverReachesTheWatermark()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // Sorts right after C0004 at 08:04: last record of the first page (page size 5).
        h.Erp.SetCustomer(MockCustomer.Create("C0004\0", MockErp.FixtureBase.AddMinutes(4), "Client fictif nul"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(12, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("invalid:control-character", dead.Reason);
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a poison id last overall stores a timestamp-only watermark and the next run does not repeat it")]
    public async Task APoisonIdLastOverallStoresATimestampOnlyWatermark()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.SetCustomer(MockCustomer.Create("Z\0", MockErp.FixtureBase.AddMinutes(13), "Client fictif nul"));

        var run = await h.RunToEndAsync(connection);
        Assert.Equal("partial", run.Status);
        Assert.Equal("2026-11-02T08:13:00.0000000+00:00", await h.WatermarkAsync(connection));

        var again = await h.RunToEndAsync(connection);
        Assert.Equal(1, again.RecordsRead);
        Assert.Equal(1, again.RecordsFailed);
        // "Z\0" is stored as "Z\uFFFD": a cleaned id is never merged with an earlier dead letter (review round 3, S-2),
        // so the overlap re-read adds one row per run. Bounded: one row per run for the record at the watermark timestamp.
        Assert.Equal(2, (await h.DeadLettersAsync()).Count);
        Assert.Equal(12, await h.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-19 lone surrogates in a name or an external id are dead lettered and the watermark advances")]
    public async Task LoneSurrogatesAreDeadLetteredAndTheWatermarkAdvances()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0003", MockErp.Fields.Name, "Client fictif \uD800", MockErp.FixtureBase.AddMinutes(3));
        h.Erp.SetCustomer(MockCustomer.Create("E\uD800", MockErp.FixtureBase.AddMinutes(13), "Client fictif id"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(2, run.RecordsFailed);
        Assert.Equal(11, run.RecordsCreated);
        var dead = await h.DeadLettersAsync();
        Assert.All(dead, d => Assert.Equal("invalid:encoding", d.Reason));
        Assert.Equal(["C0003", "E�"], dead.Select(d => d.ExternalId));
        Assert.Contains("Client fictif �", dead[0].Payload, StringComparison.Ordinal);
        Assert.Equal("2026-11-02T08:13:00.0000000+00:00", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a stream stuck at the watermark timestamp fails at the no-progress ceiling")]
    public async Task AStreamStuckAtTheWatermarkTimestampFailsAtTheNoProgressCeiling()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxRecordsPerRun = 5; // ceiling: 10 records without progress
        for (var i = 1; i <= 11; i++)
        {
            h.Erp.SetCustomer(MockCustomer.Create($"T{i:000}", MockErp.FixtureBase.AddMinutes(12), $"Client fictif lot {i}"));
        }

        var statuses = new List<string>();
        SyncRunSnapshot? last = null;
        for (var i = 0; i < 6 && last?.Status != "failed"; i++)
        {
            last = await h.RunToEndAsync(connection);
            statuses.Add(last.Status);
        }

        // Runs 1–3 progress to 08:12; run 4 starts there and meets 12 records sharing that timestamp.
        Assert.Equal(["succeeded", "succeeded", "succeeded", "failed"], statuses);
        Assert.Equal(10, last!.RecordsRead);
        Assert.StartsWith("No progress possible", last.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("T0", last.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain(h.Credential, last.ErrorSummary, StringComparison.Ordinal);

        // The 08:12 group (C0012, T001–T011) sorts by external id. Run 4 reads two pages (C0012, T001–T004; T005–T009)
        // and stops at the ceiling of 10, so T010 and T011 are never reached: 12 fixture accounts + T001–T009 = 21, each
        // linked once (no duplicate from the re-read of C0012 and T001).
        Assert.Equal(21, await h.AccountCountAsync());
        Assert.Equal(21, await h.LinkCountAsync(connection));
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|T009", await h.WatermarkAsync(connection));

        // A further run fails the same way and creates nothing: the watermark timestamp never moves past the group, so
        // T010 and T011 are not silently skipped; the run keeps failing visibly until the record limit is raised.
        var after = await h.RunToEndAsync(connection);
        Assert.Equal("failed", after.Status);
        Assert.StartsWith("No progress possible", after.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(21, await h.AccountCountAsync());
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|T009", await h.WatermarkAsync(connection));

        // Raising the limit lets the group through in one run.
        h.Options.MaxRecordsPerRun = 20;
        var raised = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", raised.Status);
        Assert.Equal(12, raised.RecordsRead); // C0012 and T001–T011, from the 08:12 watermark (overlap)
        Assert.Equal(2, raised.RecordsCreated); // T010, T011
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|T011", await h.WatermarkAsync(connection));
        Assert.Equal(23, await h.AccountCountAsync());
        Assert.Equal(23, await h.LinkCountAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a run stops reading after the first page holding a future-dated record")]
    public async Task ARunStopsAfterTheFirstPageHoldingAFutureRecord()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var now = h.Clock.GetUtcNow();
        for (var i = 1; i <= 20; i++)
        {
            h.Erp.SetCustomer(MockCustomer.Create($"F{i:000}", now.AddHours(1).AddSeconds(i), $"Client fictif futur {i}"));
        }

        var first = await h.RunToEndAsync(connection);
        Assert.Equal("partial", first.Status);
        Assert.Equal(15, first.RecordsRead); // pages 1–3; page 3 holds C0011, C0012, F001–F003
        Assert.Equal(3, first.RecordsFailed);

        var second = await h.RunToEndAsync(connection);
        Assert.Equal(5, second.RecordsRead); // C0012 (overlap) and F001–F004
        Assert.Equal(4, second.RecordsFailed);
        Assert.Equal(4, (await h.DeadLettersAsync()).Count);
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 every record of a page failing with one SQLSTATE fails the page instead of dead lettering it")]
    public async Task OneSqlStateForEveryRecordFailsThePage()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Audit.FailEveryCallWithSqlState = "23514";

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("same database error (23514)", run.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal(0, run.RecordsRead);
        Assert.Empty(await h.DeadLettersAsync());
        Assert.Null(await h.WatermarkAsync(connection));
        Assert.Equal(0, await h.AccountCountAsync());
    }
}
